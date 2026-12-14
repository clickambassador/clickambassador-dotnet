# Changelog

All notable changes to this package. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
the package follows [Semantic Versioning](https://semver.org/).

## [0.1.1] - 2026-12-14

Regenerated from the current API document (280 operations; the previous release had 206). Operations are named
here by their API id. None of the earlier operations was renamed.

### Added

- Since the previous release: account tokens with `organizations.list` and `organizations.create`; typed campaign
  `config`, `brief` and `eligibility`; drafts before posting (`drafts.*`, `creator.drafts.*`, `creator.uploads.create`);
  webhooks (`webhooks.*`); sandbox organizations (`sandbox.*`); postpaid funding with `invoices.list`; the
  organization's own AI key (`organization.ai_key.set`, `.remove`); usage rights and ad codes; invitations by handle.
- Terms of a running clipping campaign: `campaigns.terms.update` (a raise applies at once, a cut after notice and only
  to clips submitted from then on), `campaigns.terms.list`, `termsVersion` on publications, `upcomingTerms` on listings.
- Controls (`config.controls`): rules by creator level, followers, country, verified audience and track record that set
  who gets in, drafts, view approval, hold, rate and cap. `publications.views.approve` for views held for review.
- One deal for views and referrals: `campaigns.referral.link`, a referral link per clip, `analytics.campaign.clips.get`
  and `analytics.campaign.funnel.get` (by creator, angle and platform), `config.cpmBoost`.
- Budget and pacing: `campaigns.budget.lower`, `forecastExhaustedAt`, `pausedReason` and `pausedBy`, `config.boosts`,
  `config.pools`, `config.payout`, `config.onBudgetExhausted`, a monthly ceiling on automatic top-ups,
  `campaigns.clone`, `campaigns.diff`, `campaigns.cancel` with `refund`.
- Applications: `eligibility.maxActiveCreators` with a waitlist, `participations.shortlist.set`, a `score` on each
  application, `participations.approve` with `terms` or `rateCardId`, `rate_cards.*`, `participations.reject` with
  `inviteToCampaignId`.
- Recruiting: `creators.similar`, invitation sequences with two variants and `invitations.stats`, custom fields
  (`creator_fields.*`; `creator_fields.set` takes `definitions`), `creator_tasks.*`, `creators.export` and
  `creators.import`, `config.creatorReferralBonusCents` with `profile.referrals.get`.
- Content: angles with hooks and their own rate (`publications.by_angle`), `config.maxClipsPerDay` and
  `minClipsPerWeek`, asset kits by angle and platform, `publications.ad_codes.list` and
  `publications.ad_code.mark_used`.
- Company page: sections, several featured campaigns, computed track record, `organization.verification.start` and
  `.check`, a custom `slug`, `organization.page.sources` and `organization.page.analytics`; listing translations,
  live figures and example clips.
- Reporting: `reports.schedule.set`, `reports.campaigns.get`, `reports.digest.set` and `.test` (Slack or Discord),
  `exports.get`, `exports.create`, `exports.bucket.set`.
- Webhook events: `campaign.terms_changed`, `campaign.paused`, `campaign.budget_low`, `campaign.updated`,
  `application.scored`, `draft.sla_warning`, `publication.top_performer`.
- Dry runs on 85 business write operations, among them `campaigns.update`, `pause`, `resume` and `terms.update`.

### Changed

- A method of an operation that gained dry run has a `dryRun` argument before `options`: pass `options:` by name
  where it was passed by position (`client.Brands.UpdateAsync(id, body, options: ...)`).

## [0.1.0] - 2026-12-12

First release. Generated from the Click Ambassador API document version 1.0.0 (206 operations).

### Added

- `ClickAmbassadorClient` with every API operation as a typed async method, grouped by resource: business
  (organization token), creator (personal token) and the credential-free public marketplace reads.
- `RequestAsync(operationId, parameters)` for any operation by id.
- Automatic `Idempotency-Key` on every mutating call; retries with backoff and jitter on 429, 5xx and network errors,
  honouring `Retry-After`.
- One exception type per API error code, carrying status, code, message, field details and the request id.
- `...AllAsync` on every list (`IAsyncEnumerable`); `dryRun:` on the operations that support it.
- System.Text.Json source generation throughout; the library is trimming- and AOT-compatible.

[0.1.1]: https://github.com/clickambassador/clickambassador-dotnet/releases/tag/v0.1.1
[0.1.0]: https://github.com/clickambassador/clickambassador-dotnet/releases/tag/v0.1.0
