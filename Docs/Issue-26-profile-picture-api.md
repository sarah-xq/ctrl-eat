# Issue #26: Profile-picture API and persistence

## API contract

| Operation | Policy | Success | Failure |
| --- | --- | --- | --- |
| `PUT /api/users/me/profile-picture` multipart field `file` | `users.write` | `200` profile-picture metadata | `400`, `401`, `403`, `429`, `503` |
| `GET /api/users/me/profile-picture` | `users.read` | `200` private image bytes | `401`, `403`, `404`, `503` |

The API derives account identity exclusively from validated `iss` and `sub`
claims. It does not accept a route ID or client identity field.

## Upload boundary

The API rejects missing/empty files and files over 5 MiB before storage. The
multipart request cap allows form-framing overhead on top of the 5 MiB file
limit, so a file at the documented limit is accepted while one byte over is
rejected with `400`. Domain validation then parses content type and image
structure. Invalid uploads do not change the profile reference or replace the
saved object.

## Storage boundary

The Data-layer local storage implementation is a private server-side
object-storage adapter:

- account key is an issuer/subject pair;
- storage name is a SHA-256 account hash, a unique object id, and the allowed extension;
- object bytes remain in server-side `profile-pictures/` storage;
- no access token or temporary URL is returned;
- private image retrieval goes through the authorized API route.

The same pattern can be replaced by an approved object-storage implementation
without changing API identity or authorization rules.

## Atomicity and failure handling

The service validates before writing, writes a new object, saves the profile
reference, and cleans up only the uncommitted object on profile-save failure.
Because every write uses a new object name, a failed replacement leaves the
previously saved image readable with unchanged metadata. If a previous object
is replaced successfully, deletion of the previous object is best-effort
cleanup; storage/provider failures return a generic `503` and do not expose
credentials or provider details.

## Private response headers

The private image response sets `Cache-Control: private, no-store`,
`X-Content-Type-Options: nosniff`, `Vary: Authorization`, and
`Content-Disposition: inline` so neither a shared cache nor another caller can
reuse the bytes.
