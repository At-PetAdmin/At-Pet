# Local API

At-Pet listens on `http://127.0.0.1:8765` so Agents can report what they are doing and ask for
permission. Change the port under **Agents**, or set `AT_PET_PORT`, which takes precedence.

The easiest way to talk to it is `atpet-bridge` (see [integrations.md](integrations.md)). This page is the
contract for anything that calls the API directly. What worked with the 1.x and beta-V2 releases still does, with one
exception: a sender that waits for the user's answer has to [poll often enough](#permission-and-questions).

## Authentication

Every endpoint except `GET /health` needs `Authorization: Bearer <token>`. On first start At-Pet creates a
random 256-bit token for each known Agent, one for `external` callers and one for `admin`, in

    %LOCALAPPDATA%\Ni-ShuWu\At-Pet\api-security\clients.json

The folder is readable only by you and SYSTEM. If the file is damaged the API stays off and the file is left
alone; repair it, or delete it while At-Pet is closed to issue new tokens to everyone.

To add a client, close At-Pet and add an entry with a unique `id`, a normalized `agentKey`, a random `token`
of at least 32 characters (`A-Z a-z 0-9 _ -`) and `"administrator": false`. Remove an entry to revoke it.

You can turn the key requirement off under **Agents**. Then every local process has full access.

Tokens keep Agents apart and keep other Windows users out. They do not protect against a hostile program
running as you, because it can read the file too. Never forward the port to a network.

Senders look for a token in this order: `AT_PET_API_TOKEN_<AGENTKEY>`, `AT_PET_API_TOKEN`, then the store
(`AT_PET_CREDENTIALS` overrides its path). They never use the `admin` entry by themselves.

## Request rules

- `Host` must be `127.0.0.1`, `localhost` or `[::1]`, with or without the port. Any request with an `Origin`
  header is refused, so web pages cannot reach the API.
- Bodies are JSON objects of at most 1 MiB, sent as `application/json` within 10 seconds.
- At most 64 connections, 8 event streams, 16 open prompts per client and 128 in total. A connection above that is
  closed without an answer; the other limits give 429.

| Status | Meaning |
| --- | --- |
| 400 | Malformed or missing fields |
| 401 | Missing or unknown token |
| 403 | Untrusted `Host` or `Origin`, wrong Agent, or administrator only |
| 404 | Unknown route, or a prompt that is gone or not yours |
| 405 | The route does not take this method. The `Allow` header names those it takes |
| 409 | Receiving events or forwarding permissions is turned off, or the prompt to cancel belongs to a Claude Code HTTP hook, which ends it by closing its connection |
| 413, 415, 408 | Too large, not JSON, too slow |
| 429 | Too many event streams, open prompts, or commands for the pet that it has not carried out yet |

## Endpoints

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET /health` | anyone | `{"ok":true,"authenticationRequired":true}` |
| `GET /agent` | any client | Whether events and permission requests are accepted |
| `POST /agent/event` | the Agent itself | Report an event |
| `POST /agent/permission` | the Agent itself | Ask the user to allow a tool |
| `POST /agent/question` | the Agent itself | Ask the user a question |
| `GET`, `DELETE /agent/permission/<id>`, `/agent/question/<id>` | the client that asked | Poll or cancel |
| `POST /agent/native/claude-code` | Claude Code | Accepts Claude Code HTTP hooks as they are |
| `POST /agent/native/opencode` | OpenCode | Accepts events from the bundled plugin |
| `GET /state` | admin | Everything At-Pet currently knows |
| `GET /events` | admin | The same document as server-sent events, on every change |
| `POST /animation` | admin | `{"name":"sleep"}`; `idle` returns to normal |
| `POST /say` | admin | `{"text":"Hello"}` |
| `POST /summon` | admin | `{}` selects Clawd (`builtin-clawd`), `{"petId":"default"}` selects Octocat, and `{"all":true}` summons all pets |

`/event`, `/permission`, `/question` and `/agent-event/<agent>` are older names for the same routes.
An administrator may act for any Agent.

## Events

```json
{
  "agentApp": "claude-code",
  "sessionId": "conversation-1",
  "event": "tool_start",
  "message": "Read",
  "runId": "turn-1",
  "sequence": 2,
  "eventId": "unique-id",
  "toolCallId": "call-1"
}
```

Only `sessionId` and `event` are required. `agentApp` may be left out because a key belongs to one Agent. The key of
the administrator does not, and neither does a request without a key: without `agentApp`, their events are shown as
"external" and their prompts are refused with 400.

Common events are `connected`, `started`, `thinking`, `work`, `review`, `tool_start`, `tool_end`, `tool_failed`,
`completed`, `cancelled`, `error`, `idle` and `session_end`. Optional details are `model`, `source`, `isSubagent` and
`parentSessionId`.

`connected` says that the Agent was opened, which the pet does not show. After `tool_failed` the turn goes on. `error`
ends it, unless it has the `toolCallId` of a tool. When the turn of a subagent ends, it only leaves: neither the pet
nor the list of results takes it for a finished task.

Hooks often arrive late or out of order. The remaining fields let At-Pet sort that out:

- `runId` identifies one turn. A new one must come with `started`, `turn_start` or `"turnStart": true`.
  A finished run cannot be resumed, and late events for it are ignored.
- `sequence` must increase within a run and requires `runId`.
- `eventId` makes retries harmless.
- `toolCallId` tracks parallel tools separately, so one finishing leaves the others running.
- `occurredAt` (ISO 8601) orders events when there is no sequence. More than five minutes in the future is refused.

Once a session has sent `runId`, `sequence` or `occurredAt`, later events must keep sending it. Only a `connected` or
`started` that is newer than the `session_end` before it may come without `runId`. An event that breaks these rules is
still answered with 202 and then ignored, so a hook never fails because of ordering. Finished sessions disappear from
the pet after five seconds and are remembered for 30 minutes. With `session_end` or `cancelled`, a session takes its
subagents along; one that goes on comes back with its next event.

## Permission and questions

`POST /agent/permission` with `sessionId`, `toolName` and optionally `title` and `description` returns
`202` with a `requestId`. Poll it until `status` is no longer `pending`: `allowed_once` or `denied`.
Questions take `question`, optional `header` and up to 20 `choices`, and end as `answered` (with `answer`)
or `cancelled`.

A result can be read once. Only the At-Pet window can answer a prompt; no endpoint can, not even for the
administrator. If At-Pet is not reachable or refuses, senders fall back to the Agent's own prompt.

`denied` does not end the turn. The pet shows it for up to five seconds and then thinks until the next event. The event
`permission_denied` does the same when the user refused something in the Agent.

The window shows up to 20,000 characters of `description`. When there are more, it says so and warns the user, so send
all of it and do not shorten it yourself.

**Poll at least every five seconds.** A sender that has polled and then stays silent for ten seconds is taken for
gone, and its prompt disappears so that the next one can be seen. Only polls with the same key count. Time in which
the PC sleeps does not count. A prompt that is never polled stays for ten minutes, which is the limit for all of them.
The `session_end` of its session withdraws a prompt at once; the end of a turn does not, because a subagent in the
background may still be waiting.
