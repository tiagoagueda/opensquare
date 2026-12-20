# Report relay

Players without an account on the project's Forgejo can report a problem
(issue #834). The game's **Report an issue** form (Credits page) and a plain
web form send the report here. The relay checks it and files it as an issue
on a **private triage repository**, with a bot token that never leaves the
server. The maintainer moves the real reports to the public repository by
hand, so spam is never public.

It is a small ASP.NET Core service (.NET 10) that runs as a container next to
Forgejo, behind the same reverse proxy (for example `report.tiagoagueda.com`).

## What it does

- `GET /` serves the web form (`src/ReportRelay/wwwroot`). It loads nothing
  from other sites.
- `GET /api/challenge` gives a proof-of-work challenge in the
  [ALTCHA](https://altcha.org) format. The answer is the number `n`, from 0
  to `maxnumber`, for which SHA-256 of `salt` followed by `n` is
  `challenge`. The challenge is signed with HMAC and expires after 10 minutes.
  Solving it takes a player well under a second, and a flood of reports a lot
  of computing. No third-party service or tracker is involved.
- `POST /api/report` takes a form (`multipart/form-data` or URL-encoded) with
  these fields:

  | Field | Required | Limit |
  |---|---|---|
  | `title` | yes | 5 to 120 characters, one line |
  | `description` | yes | 10 to 10,000 characters |
  | `contact` | no | 200 characters |
  | `version` | no | 64 characters |
  | `platform` | no | 200 characters |
  | `source` | no | `game` or `web` |
  | `altcha` | yes | the answer: base64 of `{"algorithm","challenge","number","salt","signature"}` |
  | `attachment` | no | one file, 2 MiB at most |

  An attachment must be the game's log (UTF-8 text without control
  characters other than tab and line breaks) or a saved city (it starts with
  `OSSV`, a format version and a header length that fits the file). Anything
  else is refused. A log of up to 48 KiB is written into the issue; a larger
  log, or a save, is attached to the issue as `report.log` or `report.ossave`.

  The answer is JSON: `{"ok":true,"number":42,"attached":true}`, or
  `{"error":"<code>"}`, sometimes with `"field"`:

  | HTTP | `error` | Meaning |
  |---|---|---|
  | 400 | `invalid` | A field is missing or too long (`field` names it), or the request is not a form |
  | 403 | `proof` | The proof of work is missing, wrong, expired or already used |
  | 403 | `cross-site` | A browser sent it from a page on another site (`Sec-Fetch-Site`) |
  | 408 | `timeout` | The report took longer than two minutes to upload |
  | 413 | `too-large` | The attachment or the request is too large |
  | 415 | `attachment-type` | The attachment is neither a log nor a save |
  | 429 | `rate-limited` | Too many attempts from this address in the last hour (`Retry-After`) |
  | 429 | `daily-cap` | The day's reports are all used, or this address filed its share today (`Retry-After` until midnight UTC) |
  | 502 | `upstream` | Forgejo refused the issue or could not be reached |
  | 503 | `busy` | As many reports as the relay takes at once are in progress (`Retry-After: 30`); the attempt is not counted |

- `GET /healthz` answers `ok`.

Every issue gets the labels `source/anonymous` and `needs-triage`, looked up
by name when the relay starts (and again on the next report if Forgejo could
not be reached then). A label that does not exist is left out, with a warning
in the log.

## Safety

- **The token** is read from `FORGEJO_TOKEN` or the file named by
  `FORGEJO_TOKEN_FILE`. It is sent only to `FORGEJO_URL`, redirects are not
  followed, and it is never logged: Forgejo errors are logged by status code
  only. The tests check that it never reaches the log.
- **No request forgery**: the relay calls only the three Forgejo endpoints of
  the configured repository. Nothing from a report becomes part of an address.
- **No markup from reporters**: one-line fields have every ASCII punctuation
  mark escaped with a backslash; the description and the log are in fenced
  code blocks longer than any run of backticks inside them. Mentions
  (`@name`) and references (`#12`, `!12`) get a zero-width space after the
  sign, so a report cannot notify anyone or link itself to other issues.
  Control characters and text-direction overrides are removed.
- **Limits**: 6 attempts per address per hour (an IPv6 address counts as its
  /64, failed attempts included); 5 reports filed per address per UTC day;
  100 reports a day in all, of which the last 25 only go to addresses that
  have not filed that day, so one sender (or a few) cannot shut anonymous
  reports for everyone (issue #1062); the sizes above; and one use per
  proof-of-work answer. A challenge is tied to the address that asked for it
  (an IPv6 address as its /64): an answer sent from another address is
  refused with `proof`, so a solved challenge cannot be passed on or farmed
  out. (A player whose address changes between the challenge and the post,
  such as on a phone, just asks again.) A browser post from a page on another site is
  refused. When the day's cap is reached, the log says so once, as a
  warning. The limits are kept in memory, so a restart clears them,
  unless `RELAY_STATE_FILE` names a file on a volume: the relay then writes
  its counts there every 30 seconds (and on a clean stop) and reads them
  back at start, so a restart does not give everyone a fresh share. The file
  holds addresses with counts for today and the last hour only; keep the
  volume private to the relay and writable by the image's non-root user
  (uid 1654: `chown 1654` the folder once). A missing or damaged file is ignored.
- **Memory**: at most 8 reports are handled at once; more get `busy` before
  their bodies are read. Each holds its attachment once: the upload is read
  straight into one buffer, which is sent on to Forgejo as it is (nothing is
  spooled to `/tmp`; issue #1168), and a large log is checked
  without being turned into text, so 8 reports of 2 MiB stay far inside the
  sample's 256 MB, and a flood of uploads cannot make the container restart
  and forget the limits. A sender gets two minutes to upload a report, so slow
  uploads cannot hold the places for long. If you raise
  `RELAY_MAX_ATTACHMENT_BYTES`, keep `RELAY_MAX_CONCURRENT_REPORTS` times
  the attachment well under the container's memory.
- **A leaked token** can at worst file spam issues in the triage repository:
  the bot account can do nothing else.

## Deploying

The coordinator does these steps once; nothing in the game changes.

1. **The triage repository.** Create a private repository, for example
   `tiagoagueda/opensquare-reports`, with issues on and everything else
   (code, pull requests, wiki, releases, packages, actions) off. Add the two
   labels: `source/anonymous` and `needs-triage`.
2. **The bot account.** Create a user, for example `opensquare-reports`,
   with a long random password, marked **restricted** (it sees only what it is
   added to) and not an administrator. Give it write access to that one
   repository's issues and nothing else:
   - if the repository belongs to an organisation, add the bot to a team whose
     only unit is **Issues** with write access, limited to that repository;
   - if it belongs to a user, add the bot as a collaborator with **Write**.
   Labels set when the issue is created need write access to issues; with less,
   Forgejo drops them.
3. **The token.** Sign in as the bot and create an access token with only the
   **issue: read and write** scope (`write:issue`), for that repository if
   your Forgejo version offers repository-specific tokens. Put it in
   `secrets/report_relay_token` beside the compose file (mode 600).
4. **The proof-of-work key.** Put a random key of at least 32 characters in
   `secrets/report_relay_altcha_key`, for example from
   `openssl rand -hex 32`. Without it, the relay makes a new key at every
   start, which only cancels the challenges handed out before.
5. **Attachments.** Forgejo takes `.log` files by default. For saves, add
   `.ossave` to `[attachment] ALLOWED_TYPES` in Forgejo's `app.ini`, and check
   that `MAX_SIZE` (in MiB) is at least 2. If an attachment is refused, the
   issue is still filed and says the file could not be attached.
6. **The container.** Copy `compose.sample.yml` into the compose file that
   runs Forgejo, set `FORGEJO_REPO` and the network names, then
   `docker compose up -d --build report-relay`. `docker compose logs
   report-relay` should show no warning about labels.
7. **The reverse proxy.** Route `report.tiagoagueda.com` to
   `report-relay:8080` over HTTPS (the web form's check needs a secure page).
   The proxy must add the client's address to `X-Forwarded-For`, allow request
   bodies of at least 3 MB, and its address or network must be in
   `RELAY_TRUSTED_PROXIES`. Without that, every player has the proxy's
   address and shares one hourly limit. For example, with nginx:

   ```nginx
   server {
       server_name report.tiagoagueda.com;
       client_max_body_size 3m;
       location / {
           proxy_pass http://report-relay:8080;
           proxy_set_header Host $host;
           proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
           proxy_set_header X-Forwarded-Proto $scheme;
       }
   }
   ```

   Caddy adds the header itself: `report.tiagoagueda.com { reverse_proxy
   report-relay:8080 }`.
8. **Check it** as someone with no account: send a report from the web form
   and one from the game (Credits, **Report an issue**), and see both arrive
   in the triage repository with the two labels.

The game sends reports to the address in its settings, `ReportServer` in
`settings.json`, which is `https://report.tiagoagueda.com` unless changed.

## Settings

| Variable | Default | Meaning |
|---|---|---|
| `FORGEJO_URL` | (required) | Forgejo's address as the container reaches it, such as `http://forgejo:3000` |
| `FORGEJO_REPO` | (required) | The triage repository, `owner/name` |
| `FORGEJO_TOKEN` or `FORGEJO_TOKEN_FILE` | (required) | The bot's token, or a file holding it |
| `ALTCHA_HMAC_KEY` or `ALTCHA_HMAC_KEY_FILE` | random at each start | Key that signs the challenges, 32 characters or more |
| `RELAY_LABELS` | `source/anonymous,needs-triage` | Labels every report gets, by name |
| `RELAY_TRUSTED_PROXIES` | loopback only | Proxies whose `X-Forwarded-For` is believed: addresses or CIDR ranges, comma-separated |
| `RELAY_PER_IP_PER_HOUR` | 6 | Attempts per address (IPv6 /64) per hour |
| `RELAY_DAILY_CAP` | 100 | Reports per UTC day, from everyone |
| `RELAY_PER_IP_PER_DAY` | 5 | Reports filed per address (IPv6 /64) per UTC day |
| `RELAY_DAILY_KEPT_FOR_NEW` | 25 | Of the daily cap, how many only addresses that have not filed that day may take |
| `RELAY_MAX_CONCURRENT_REPORTS` | 8 | Reports handled at once; more get `busy` |
| `RELAY_STATE_FILE` | none | A file on a writable volume where the limits are kept across a restart (for example `/state/limits.json`) |
| `RELAY_MAX_ATTACHMENT_BYTES` | 2097152 | Largest attachment |
| `RELAY_INLINE_LOG_BYTES` | 49152 | Largest log written into the issue; larger ones are attached |
| `ALTCHA_MAX_NUMBER` | 100000 | The work of a challenge: on average half this many SHA-256 hashes |
| `ALTCHA_TTL_SECONDS` | 600 | How long a challenge can be answered |

A setting that is wrong stops the relay at start, with a message that names it
(never its value).

## Triage

Every report arrives in the triage repository labelled `needs-triage`. Close
spam and duplicates there. For a real report, open an issue in the public
repository with the usual four parts (see CONTRIBUTING.md), copy what matters,
**leave out the contact**, and link back to the report; then close the report.
Write to the contact only if the reporter asked for an answer.

## Developing

```
dotnet test Tools/report-relay/ReportRelay.slnx
```

The tests cover the proof of work (solved by the game's own solver,
`Assets/OpenSquare/Core/Reports/AltchaSolver.cs`, linked into the test
project), the limits, the checks on a report, the issue text, and the whole
endpoint against a fake Forgejo. The relay is not part of
`DotNet/OpenSquare.Pure.sln`; CI runs its tests in a job of their own in
`.forgejo/workflows/dotnet-tests.yml`, and builds its image there (issue
#1005), so a change to the game's report form that breaks the relay's
contract turns the run red.

To run it locally against a test repository:

```
cd Tools/report-relay/src/ReportRelay
FORGEJO_URL=https://source.example FORGEJO_REPO=me/test FORGEJO_TOKEN=... dotnet run
```

The lengths in `ReportRules` and the game's `ReportDraft` must match; a test
reads the game's file to check.
