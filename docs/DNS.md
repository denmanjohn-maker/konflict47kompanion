# DNS

DNS is on Cloudflare. `https://konflikt47kompanion.net` is the one real address; the others redirect to it, so Railway needs one custom domain and sign-in cookies stay on one host.

| Zone | Name | Type | Content | Proxied |
|---|---|---|---|---|
| konflikt47kompanion.net | `@` | CNAME | target shown by Railway | yes |
| konflikt47kompanion.net | `_railway-verify` | TXT | value shown by Railway | — |
| konflikt47kompanion.net | `www`, `app` | CNAME | konflikt47kompanion.net | yes |
| jdtechprojects.net | `k47`, `kompanion` | CNAME | konflikt47kompanion.net | yes |

Both zones use SSL/TLS mode **Full**.

## Redirects

Each zone has one Single Redirect rule covering its own short names:

- **When:** `http.host in {"www.konflikt47kompanion.net" "app.konflikt47kompanion.net"}`, or on the other zone `http.host in {"k47.jdtechprojects.net" "kompanion.jdtechprojects.net"}`
- **Then:** 301 to `concat("https://konflikt47kompanion.net", http.request.uri.path)`, keeping the query string

## Check

```bash
curl -sI "https://k47.jdtechprojects.net/lists?a=1"
```

The answer should be a 301 with `location: https://konflikt47kompanion.net/lists?a=1`.
