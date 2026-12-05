# Security rules

- This repository is public. Treat every committed file as public.
- Never commit cTrader client secrets, access tokens, refresh tokens, broker passwords, API keys, or private account identifiers.
- Do not send credentials in screenshots or chat messages.
- Use environment secrets in the eventual hosting platform.
- Webhook URLs should contain a high-entropy secret path or use a verified signature mechanism; rotate the secret if exposed.
- Reject unknown symbols, malformed prices, stale timestamps, duplicate event IDs and signals outside the demo allowlist.
- Keep trading disabled until manual demo validation is complete.
