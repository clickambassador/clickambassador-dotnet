# Security

Report a vulnerability in this SDK or in the Click Ambassador API to **security@clickambassador.com**. Please do not
open a public issue for it.

Include what you found, how to reproduce it and the version you used. We acknowledge reports within three working days
and tell you when a fix ships.

Never put an API token in an issue, a pull request or a log. If a token was exposed, revoke it at
https://clickambassador.com (Developers page) or with `tokens.revoke`, then create a new one.

Releases carry a build-provenance attestation. Verify a downloaded artifact with:

```sh
gh attestation verify <file> --repo clickambassador/clickambassador-dotnet
```
