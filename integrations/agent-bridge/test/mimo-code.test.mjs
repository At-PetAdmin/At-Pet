import { strict as assert } from 'node:assert';
import { copyFile, mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import test from 'node:test';

test('MiMo Code observes session and tool activity through the authenticated gateway', async (t) => {
  const dir = await mkdtemp(join(tmpdir(), 'at-pet-mimo-'));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const pluginPath = join(dir, 'at-pet.mjs');
  await copyFile(new URL('../../agent-plugins/mimo-code/at-pet.js', import.meta.url), pluginPath);
  await copyFile(new URL('../client-auth.mjs', import.meta.url), join(dir, 'at-pet-client-auth.mjs'));
  const key = 'AT_PET_API_TOKEN_MIMOCODE';
  const previousToken = process.env[key];
  const previousUrl = process.env.AT_PET_URL;
  process.env[key] = 'mimo-test-credential';
  process.env.AT_PET_URL = 'http://127.0.0.1:8484';
  t.after(() => {
    if (previousToken === undefined) delete process.env[key];
    else process.env[key] = previousToken;
    if (previousUrl === undefined) delete process.env.AT_PET_URL;
    else process.env.AT_PET_URL = previousUrl;
  });
  const events = [];
  t.mock.method(globalThis, 'fetch', async (url, init) => {
    events.push({ url, ...JSON.parse(init.body), token: init.headers.get('Authorization') });
    return new Response(null, { status: 202 });
  });
  const { default: plugin } = await import(pathToFileURL(pluginPath));
  const hooks = await plugin.server();
  const emit = (type, properties) => hooks.event({ event: { type, properties } });
  await emit('session.created', { sessionID: 'child', info: { parentID: 'parent' } });
  await hooks['tool.execute.before']({ sessionID: 'child' });
  await hooks['tool.execute.after']({ sessionID: 'child' });
  await emit('session.status', { sessionID: 'child', status: { type: 'idle' } });
  await emit('session.idle', { sessionID: 'child' });
  await emit('session.status', { sessionID: 'child', status: { type: 'busy' } });
  await emit('session.deleted', { sessionID: 'child' });
  assert.deepEqual(events.map(({ event }) => event), ['session_start', 'tool_start', 'tool_end', 'done', 'thinking', 'session_end']);
  assert.deepEqual(events.map(({ sequence }) => sequence), [1, 2, 3, 4, 1, 2]);
  assert.deepEqual(events.map(({ turnStart }) => turnStart), [true, false, false, false, true, false]);
  assert.notEqual(events[0].runId, events[4].runId);
  for (const event of events) {
    assert.equal(event.agentApp, 'mimocode');
    assert.equal(event.parentSessionId, 'parent');
    assert.equal(event.url, 'http://127.0.0.1:8484/agent/event');
    assert.equal(event.token, 'Bearer mimo-test-credential');
  }
});
