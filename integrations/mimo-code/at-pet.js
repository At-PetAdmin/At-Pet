import { authenticatedFetch } from './at-pet-client-auth.mjs';
import { randomUUID } from 'node:crypto';

const agentApp = 'mimocode';
const baseUrl = process.env.AT_PET_URL || 'http://127.0.0.1:8765';

export default {
  id: 'at-pet-mimo-code',
  async server() {
    const sessions = new Map();

    function report(sessionId, event, parentSessionId) {
      if (typeof sessionId !== 'string' || !sessionId) return;
      const ends = ['done', 'error', 'cancelled'].includes(event);
      let session = sessions.get(sessionId);
      // Only what was running can finish, and only once: MiMo Code says twice that it is idle, also after an error.
      if (ends && session?.turn !== 'running') return;
      const turnStart = !session || (event === 'thinking' && session.turn === 'finished');
      if (turnStart) {
        session = { runId: randomUUID(), sequence: 0, turn: 'running', parentSessionId: session?.parentSessionId };
        sessions.set(sessionId, session);
      }
      if (event === 'connected') session.turn = 'expected';
      if (event === 'thinking') session.turn = 'running';
      if (ends) session.turn = 'finished';
      if (typeof parentSessionId === 'string' && parentSessionId) session.parentSessionId = parentSessionId;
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
          report(id, 'connected', props.info?.parentID);
        } else if (event.type === 'session.status') {
          if (props.status?.type === 'busy') report(id, 'thinking');
          if (props.status?.type === 'idle') report(id, 'done');
        } else if (event.type === 'session.idle') {
          report(id, 'done');
        } else if (event.type === 'session.error') {
          report(id, props.error?.name === 'MessageAbortedError' ? 'cancelled' : 'error');
        } else if (event.type === 'session.deleted') {
          report(id, 'session_end');
        }
      },
      async 'tool.execute.before'({ sessionID }) { report(sessionID, 'tool_start'); },
      async 'tool.execute.after'({ sessionID }) { report(sessionID, 'tool_end'); },
    };
  },
};
