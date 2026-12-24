# Security policy

## Supported versions

Security fixes target the current `main` development line and the latest published
beta when a fix is practical. This is a Public Beta project; older Release assets
may not receive backports. A new release note or maintainer statement is required
before claiming support for any older version.

## Reporting a vulnerability

Use [GitHub private vulnerability reporting](https://github.com/WPBase-MobileCore/MobileCore-SDK/security/advisories/new).
If it is unavailable, contact [@Jimmyxiao2009](https://github.com/Jimmyxiao2009)
privately. Do not open a public issue or PR containing exploit details, credentials,
private keys, or personal data.

Include the SDK version, affected integration, impact, and minimal reproduction with
synthetic data. Maintainers will coordinate disclosure and a fix; please do not test
against production or other users' accounts.

## Scope

Report package-signing, service-credential, or production-data concerns through the
same private channel. Signing keys and production credentials are managed outside this
repository. CI builds must remain unsigned and must not receive production secrets.
