import { Plugin } from "@opencode/plugin"
import { randomUUID } from "node:crypto"
import { authenticatedFetch } from "./client-auth.mjs"

const apiBase = (process.env.AT_PET_URL || "http://127.0.0.1:8765").replace(/\/+$/, "")
const permissionPollIntervalMs = 500
const requestTimeoutMs = 2000
const denial = "Permission denied in At-Pet."

async function atPetFetch(path: string, init: RequestInit = {}, signal?: AbortSignal) {
  const controller = new AbortController()
  const abortFromParent = () => controller.abort()
  if (signal?.aborted) controller.abort()
  else signal?.addEventListener("abort", abortFromParent, { once: true })
  const timeout = setTimeout(() => controller.abort(), requestTimeoutMs)
  try {
    return await authenticatedFetch(apiBase, path, { ...init, signal: controller.signal }, "opencode")
  } finally {
    clearTimeout(timeout)
    signal?.removeEventListener("abort", abortFromParent)
  }
}

// OpenCode reports a turn as an execution. The other names are older, and both may arrive for the same turn.
const beginnings = new Set(["session.execution.started", "busy"])
const endings = new Set(["session.execution.succeeded", "session.execution.failed", "session.execution.interrupted",
  "session.error", "session.idle", "idle"])

type Session = { runId: string; sequence: number; turn: "expected" | "running" | "finished"; parentID: string }
const sessions = new Map<string, Session>()

function report(sourceEvent: string, sessionID: string, details: Record<string, unknown>, signal: AbortSignal) {
  const moment = sourceEvent === "session.status" ? String(details.statusType) : sourceEvent
  let session = sessions.get(sessionID)
  // Only what was running can finish, and only once.
  if (endings.has(moment) && session?.turn !== "running") return
  const turnStart = !session || (beginnings.has(moment) && session.turn === "finished")
  if (!session || turnStart) {
    session = { runId: randomUUID(), sequence: 0, turn: "running", parentID: session?.parentID ?? "" }
    sessions.set(sessionID, session)
    if (sessions.size > 4096) sessions.delete(sessions.keys().next().value!)
  }
  if (sourceEvent === "session.created") session.turn = "expected"
  if (beginnings.has(moment)) session.turn = "running"
  if (endings.has(moment)) session.turn = "finished"
  if (typeof details.parentID === "string") session.parentID = details.parentID
  if (sourceEvent === "session.deleted") sessions.delete(sessionID)

  const payload = { ...details, sourceEvent, sessionID, parentID: session.parentID, turnStart, runId: session.runId,
    sequence: ++session.sequence, eventId: randomUUID(), occurredAt: new Date().toISOString() }
  void atPetFetch("/agent-event/opencode", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
  }, signal).catch(() => undefined)
}

function delay(milliseconds: number) {
  return new Promise((resolve) => setTimeout(resolve, milliseconds))
}

async function requestPermission(input: {
  sessionID: string
  action: string
  resources: readonly string[]
}, signal: AbortSignal): Promise<"allow" | "deny" | undefined> {
  let requestId = ""
  try {
    const response = await atPetFetch("/permission", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        sessionId: input.sessionID,
        agentApp: "opencode",
        toolName: input.action,
        description: input.resources.join("\n"),
      }),
    }, signal)
    if (!response.ok) return undefined

    const accepted = await response.json() as { requestId?: unknown }
    if (typeof accepted.requestId !== "string") return undefined
    requestId = accepted.requestId

    // At once for the first time. From then on At-Pet notices when OpenCode is gone.
    for (; !signal.aborted; await delay(permissionPollIntervalMs)) {
      let result: Response
      try {
        result = await atPetFetch(`/permission/${encodeURIComponent(requestId)}`, {}, signal)
      } catch {
        if (signal.aborted) return undefined
        continue
      }
      if (result.status === 404) return undefined
      if (!result.ok) continue

      const decision = await result.json() as { status?: unknown }
      if (decision.status === "allowed_once") return "allow"
      if (decision.status === "denied") return "deny"
    }
  } catch {
    return undefined
  } finally {
    if (requestId) {
      await atPetFetch(`/permission/${encodeURIComponent(requestId)}`, { method: "DELETE" })
        .catch(() => undefined)
    }
  }
}

export default Plugin.define({
  id: "at-pet-agent-monitor",
  setup: async (ctx) => {
    const controller = new AbortController()
    const registrations = [
      await ctx.tool.hook("execute.before", (event) => {
        report("tool.execute.before", event.sessionID, { toolName: event.tool }, controller.signal)
      }),
      await ctx.tool.hook("execute.after", (event) => {
        const error = event.status === "error" ? JSON.stringify(event.error) : undefined
        report("tool.execute.after", event.sessionID, {
          toolName: event.tool,
          // What the user refused has not failed.
          statusType: error?.includes(denial) ? "denied" : event.status,
          statusMessage: error,
        }, controller.signal)
      }),
      await ctx.permission.hook("evaluate", async (event) => {
        if (event.effect !== "ask") return
        const decision = await requestPermission(event, controller.signal)
        if (decision === "allow") event.effect = "allow"
        if (decision === "deny") {
          event.effect = "deny"
          event.message = denial
        }
      }),
    ]

    void (async () => {
      for await (const event of ctx.event.subscribe({ signal: controller.signal })) {
        const data = event.data as Record<string, any>
        if (typeof data.sessionID !== "string" || !data.sessionID) continue
        if (event.type === "session.created") {
          report(event.type, data.sessionID, { parentID: data.parentID }, controller.signal)
        } else if (event.type === "session.status") {
          report(event.type, data.sessionID, { statusType: data.status?.type, statusMessage: data.status?.message }, controller.signal)
        } else if (event.type === "session.deleted" || beginnings.has(event.type) || endings.has(event.type)) {
          report(event.type, data.sessionID, { statusType: data.error?.name, statusMessage: data.error?.message }, controller.signal)
        }
      }
    })().catch(() => undefined)

    return async () => {
      controller.abort()
      await Promise.all(registrations.map((registration) => registration.dispose()))
    }
  },
})
