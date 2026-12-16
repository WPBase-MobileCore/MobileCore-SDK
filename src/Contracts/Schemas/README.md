# MobileCore v2 Contracts

This directory contains the R1 contract baseline for the open ecosystem APIs.

| File | Purpose |
|---|---|
| `common.schema.json` | IDs, scopes, audience, consent, content references, deep links, pagination and ProblemDetails |
| `app-registry.schema.json` | Developer app registration, versions, scopes, activity/content/card type declarations |
| `oauth.schema.json` | Authorization Code + PKCE, token, refresh, revoke and consent contracts |
| `activity.schema.json` | Presence, Live Activity and Activity Event contracts |
| `content-card.schema.json` | Card envelope and restricted declarative template node set |
| `share.schema.json` | Post/DM/system share and Windows DataPackage envelope |
| `card-types/petrichor.track.schema.json` | Public Petrichor track payload allowlist |
| `card-types/novreader.book.schema.json` | Public NovReader book/user-selected quote payload allowlist |

## Rules

1. All schemas use JSON Schema 2020-12.
2. Unknown fields are rejected on protocol envelopes unless a schema explicitly allows a registered payload object.
3. Activity sharing and history default to off. Client requests cannot grant consent to themselves.
4. `app_id` and `user_id` on Activity requests are derived from the access token, not trusted from client input.
5. Card templates are data only. The allowed node set is closed and recursive depth is bounded by the validator.
6. Card payloads are validated against the registered card type schema. The examples here are first-party reference schemas.
7. IDs are identifiers, not authorization. Every resolve/read endpoint must enforce server-side ownership, consent, audience and block policy.
8. Windows system share identity is untrusted. The server resolves authority from the opaque `share_ref`.
