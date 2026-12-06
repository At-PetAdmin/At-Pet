import { authenticatedFetch } from './at-pet-client-auth.mjs';
import { randomUUID } from 'node:crypto';

const agentApp = 'mimocode';
const baseUrl = process.env.AT_PET_URL || 'http://127.0.0.1:8765';

export default {
  id: 'at-pet-mimo-code',
  async server() {
    const sessions = new Map();

    function report(sessionId, event, { parentSessionId, turnStart = false } = {}) {
      if (typeof sessionId !== 'string' || !sessionId) return;
      let session = sessions.get(sessionId);
      if (!session || (turnStart && session.idle)) {
        session = { runId: randomUUID(), sequence: 0, parentSessionId: session?.parentSessionId };
        sessions.set(sessionId, session);
        turnStart = true;
      }
      if (typeof parentSessionId === 'string' && parentSessionId) session.parentSessionId = parentSessionId;
      if (event === 'done') session.idle = true;
      if (event === 'session_end') sessions.delete(sessionId);
      if (sessions.size > 4096) sessions.delete(sessions.keys().next().value);

      // Leave the vendor's tool and permission handling on its own path.
      const payload = { agentApp, sessionId, event, turnStart, parentSessionId: session.parentSessionId,
        runId: session.runId, sequence: ++session.sequence, eventId: randomUUID() };
      void Promise.resolve().then(() => authenticatedFetch(baseUrl, '/agent/event', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload),
        signal: AbortSignal.timeout(1500),
      }, agentApp)).catch(() => {});
    }

    return {
      async event({ event }) {
        const props = event.properties;
        if (!props) return;
        const id = props.sessionID || props.info?.id;
        if (event.type === 'session.created') {
          report(id, 'session_start', { parentSessionId: props.info?.parentID, turnStart: true });
        } else if (event.type === 'session.status') {
          if (props.status?.type === 'busy') report(id, 'thinking', { turnStart: true });
          if (props.status?.type === 'idle' && !sessions.get(id)?.idle) report(id, 'done');
        } else if (event.type === 'session.idle' && !sessions.get(id)?.idle) {
          report(id, 'done');
        } else if (event.type === 'session.error') {
          report(id, 'error');
        } else if (event.type === 'session.deleted') {
          report(id, 'session_end');
        }
      },
      async 'tool.execute.before'({ sessionID }) { report(sessionID, 'tool_start'); },
      async 'tool.execute.after'({ sessionID }) { report(sessionID, 'tool_end'); },
    };
  },
};
