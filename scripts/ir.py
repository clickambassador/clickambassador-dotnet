"""Reads openapi/openapi.json into a small language-neutral model.

Shared, byte for byte, by the Click Ambassador SDK generators. Standard library only.

Types are tuples: ("str",) ("int",) ("num",) ("bool",) ("datetime",) ("any",)
("array", T) ("map", T) ("ref", StructName) ("opt", T).
"""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SPEC = json.loads((ROOT / "openapi" / "openapi.json").read_text())
COMPONENTS = SPEC["components"]["schemas"]
API_VERSION = SPEC["info"]["version"]
PREFIX = "/api/v1"


def words(s):
    return [w.lower() for w in re.findall(r"[A-Z]+(?=[A-Z][a-z])|[A-Z]?[a-z]+\d*|[A-Z]+\d*|\d+", s)]


def pascal(s):
    return "".join(w.capitalize() for w in words(s))


def snake(s):
    return "_".join(words(s))


class Field:
    def __init__(self, json_name, type_, required, doc):
        self.json = json_name
        self.nullable = type_[0] == "opt"
        self.type = type_[1] if self.nullable else type_
        self.required = required
        self.doc = doc


class Struct:
    def __init__(self, name, doc, request):
        self.name = name
        self.doc = doc
        self.request = request  # reached from a request body: null and absent differ
        self.fields = []


structs = {}
_signatures = {}


def _is_struct(s):
    return s.get("type") == "object" and bool(s.get("properties"))


def field_doc(s):
    parts = []
    target = s
    if "$ref" in s:
        target = COMPONENTS[s["$ref"].rsplit("/", 1)[1]]
    if s.get("description"):
        parts.append(s["description"].strip())
    variants = target.get("oneOf") or target.get("anyOf") or []
    real = [v for v in variants if v.get("type") != "null"]
    if len(real) == 1:
        target = real[0]
        if not parts and target.get("description"):
            parts.append(target["description"].strip())
    elif len(real) > 1:
        tags = []
        for v in real:
            v = COMPONENTS[v["$ref"].rsplit("/", 1)[1]] if "$ref" in v else v
            for key, prop in v.get("properties", {}).items():
                if "const" in prop:
                    tags.append(f"`{key}: {json.dumps(prop['const'])}`")
                    break
        parts.append("One of several shapes" + (" (" + ", ".join(tags) + ")" if tags else "") + "; see the API reference")
    if "enum" in target:
        parts.append("One of: " + ", ".join(f"`{v}`" for v in target["enum"]))
    if "const" in target:
        parts.append(f"Always `{json.dumps(target['const'])}`")
    if target.get("format") in ("uuid", "uri", "email", "date", "date-time"):
        parts.append({"date": "A date, YYYY-MM-DD", "date-time": "RFC 3339 timestamp"}.get(target["format"], target["format"].upper() if target["format"] != "email" else "Email address"))
    return ". ".join(p.rstrip(".") for p in parts) + ("." if parts else "")


def _define(name, s, request, component=False):
    sig = json.dumps(s, sort_keys=True)
    while not component and name in COMPONENTS:  # an inline schema never takes a named schema's name
        name += "Inline"
    if name in structs:
        if _signatures[name] != sig:
            raise SystemExit(f"two different schemas would both be named {name}")
        return name
    _signatures[name] = sig
    st = Struct(name, (s.get("description") or "").strip(), request)
    structs[name] = st
    required = set(s.get("required", []))
    for key, prop in s["properties"].items():
        st.fields.append(Field(key, resolve(prop, name + pascal(key), request), key in required, field_doc(prop)))
    return name


def resolve(s, hint, request=False):
    """Schema -> type. Object schemas with properties become named structs."""
    if not isinstance(s, dict) or not (set(s) - {"description", "default"}):
        return ("any",)
    if "$ref" in s:
        name = s["$ref"].rsplit("/", 1)[1]
        target = COMPONENTS[name]
        if _is_struct(target):
            return ("ref", _define(name, target, request, component=True))
        return resolve(target, name, request)
    for key in ("anyOf", "oneOf"):
        if key in s:
            real = [v for v in s[key] if v.get("type") != "null"]
            nullable = len(real) < len(s[key])
            inner = resolve(real[0], hint, request) if len(real) == 1 else ("any",)
            return ("opt", inner) if nullable and inner[0] != "opt" else inner
    t = s.get("type")
    nullable = False
    if isinstance(t, list):
        nullable = "null" in t
        rest = [x for x in t if x != "null"]
        t = rest[0] if len(rest) == 1 else None
    if t == "string":
        out = ("datetime",) if s.get("format") == "date-time" else ("str",)
    elif t == "integer":
        out = ("int",)
    elif t == "number":
        out = ("num",)
    elif t == "boolean":
        out = ("bool",)
    elif t == "array":
        out = ("array", resolve(s.get("items", {}), hint + "Item", request))
    elif t == "object" and s.get("properties"):
        out = ("ref", _define(hint, s, request))
    elif t == "object":
        ap = s.get("additionalProperties")
        out = ("map", resolve(ap, hint + "Value", request) if isinstance(ap, dict) else ("any",))
    else:
        out = ("any",)
    return ("opt", out) if nullable else out


class Param:
    def __init__(self, p):
        self.name = p["name"]
        self.required = bool(p.get("required"))
        self.type = resolve(p["schema"], "")
        assert self.type[0] in ("str", "int", "bool", "datetime"), p
        if self.type[0] == "datetime":
            self.type = ("str",)
        self.doc = field_doc({**p["schema"], "description": p.get("description", "")})


class Op:
    def __init__(self, method, path, o):
        self.id = o["operationId"]
        self.name = pascal(self.id)
        self.method = method.upper()
        self.path = path
        self.summary = o["summary"].strip()
        self.description = (o.get("description") or "").strip()
        self.audience = o["x-ca-audience"]
        self.scopes = o["x-ca-scopes"]
        self.flags = o["x-ca-flags"]
        self.dry_run = bool(o["x-ca-dry-run"])
        self.public = o["security"] == []
        self.path_params = re.findall(r"\{(\w+)\}", path)
        params = [p for p in o.get("parameters", []) if "$ref" not in p]
        assert {p["name"] for p in params if p["in"] == "path"} == set(self.path_params), self.id
        self.query = [Param(p) for p in params if p["in"] == "query"]
        self.body = None
        self.body_required = False
        rb = o.get("requestBody")
        if rb:
            self.body = resolve(rb["content"]["application/json"]["schema"], self.name + "Body", True)
            self.body_schema = rb["content"]["application/json"]["schema"]
            self.body_required = bool(rb.get("required"))
        ok = next(r for code, r in sorted(o["responses"].items()) if code.startswith("2"))
        self.csv = "text/csv" in ok["content"]
        self.response_schema = ok["content"]["application/json"]["schema"]
        props = self.response_schema["properties"]
        assert "data" in props, self.id
        self.unwrap = list(props) == ["data"]  # { data } answers hand back the data itself
        names = {q.name for q in self.query}
        self.pagination = None
        if "pagination" in props:
            self.pagination = "offset" if "offset" in names else "page"
            assert self.pagination == "offset" or "page" in names, self.id

    def resolve_response(self):
        s = self.response_schema
        self.response = resolve(s["properties"]["data"] if self.unwrap else s, self.name + "Response")
        if self.pagination:
            st = structs[self.response[1]]
            data = next(f for f in st.fields if f.json == "data")
            assert data.type[0] == "array", self.id
            self.item = data.type[1]
            page = structs[next(f for f in st.fields if f.json == "pagination").type[1]]
            self.page_fields = {f.json for f in page.fields}


def load_ops():
    ops = [Op(m, p, o) for p, item in SPEC["paths"].items() for m, o in item.items()]
    for op in ops:  # after every request body, so request types are marked as such first
        op.resolve_response()
    return ops


def tree(ops):
    """Operation ids grouped by resource: {"children": {name: node}, "ops": [(verb, op)]}."""
    root = {"children": {}, "ops": [], "path": []}
    for op in ops:
        *resources, verb = op.id.split(".")
        node = root
        for r in resources:
            node = node["children"].setdefault(r, {"children": {}, "ops": [], "path": node["path"] + [r]})
        node["ops"].append((verb, op))
    return root


def walk(node):
    for child in node["children"].values():
        yield child
        yield from walk(child)


def example(s, full, depth=0):
    """A value that satisfies the schema: every property when full, else only what is required."""
    if not isinstance(s, dict) or not (set(s) - {"description", "default"}):
        return {"anything": [1, "two", None]} if full else None
    if "$ref" in s:
        return example(COMPONENTS[s["$ref"].rsplit("/", 1)[1]], full, depth + 1)
    for key in ("anyOf", "oneOf"):
        if key in s:
            real = [v for v in s[key] if v.get("type") != "null"]
            if len(real) < len(s[key]) and not full:
                return None
            return example(real[0], full, depth)
    t = s.get("type")
    if isinstance(t, list):
        if "null" in t and not full:
            return None
        t = next(x for x in t if x != "null")
    if "const" in s:
        return s["const"]
    if "enum" in s:
        return s["enum"][0]
    if t == "string":
        return {"date-time": "2026-01-02T03:04:05.000Z", "date": "2026-01-02", "uuid": "3f2b8c1e-5d4a-4c3b-9e2f-1a2b3c4d5e6f",
                "uri": "https://example.com/x", "email": "someone@example.com"}.get(s.get("format"), "text")
    if t == "integer":
        return 12345
    if t == "number":
        return 1.5
    if t == "boolean":
        return True
    if t == "array":
        return [example(s.get("items", {}), full, depth)] if full else []
    if t == "object":
        if s.get("properties"):
            required = set(s.get("required", []))
            return {k: example(v, full, depth) for k, v in s["properties"].items() if full or k in required}
        ap = s.get("additionalProperties")
        return {"key": example(ap, full, depth)} if full and isinstance(ap, dict) else {}
    return None


def fixtures(ops):
    return {
        variant: {
            "responses": {op.id: example(op.response_schema, variant == "full") for op in ops},
            "bodies": {op.id: example(op.body_schema, variant == "full") for op in ops if op.body and op.body[0] == "ref"},
        }
        for variant in ("full", "minimal")
    }


def one_line(text):
    return " ".join(text.split())
