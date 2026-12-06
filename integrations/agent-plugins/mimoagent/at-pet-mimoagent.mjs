import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { authenticatedFetch } from './client-auth.mjs';

const agentApp = 'xiaomimimoagent';
const baseUrl = process.env.AT_PET_URL || 'http://127.0.0.1:8765';
const sessionId = randomUUID();
let sequence = 0;

async function report(event) {
  try {
    await authenticatedFetch(baseUrl, '/agent/event', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ agentApp, sessionId, event, runId: sessionId, sequence: ++sequence,
        eventId: randomUUID(), turnStart: sequence === 1 }),
      signal: AbortSignal.timeout(1000),
    }, agentApp);
  } catch {
    // Monitoring should never prevent the user's CLI from running.
  }
}

const started = report('session_start');
const child = spawn(process.platform === 'win32' ? 'mimoagent.exe' : 'mimoagent', process.argv.slice(2), {
  stdio: 'inherit',
});
let launchFailed = false;
child.on('error', (error) => {
  launchFailed = true;
  console.error(`Could not run mimoagent: ${error.message}`);
});

let interrupted = false;
const cancel = () => {
  interrupted = true;
  if (process.platform !== 'win32') child.kill('SIGINT');
};
const terminate = () => child.kill('SIGTERM');
process.on('SIGINT', cancel);
process.on('SIGTERM', terminate);
child.once('close', async (code, signal) => {
  process.off('SIGINT', cancel);
  process.off('SIGTERM', terminate);
  await started;
  await report(interrupted || signal ? 'cancelled' : code === 0 ? 'done' : 'error');
  process.exitCode = launchFailed ? 127 : interrupted || signal === 'SIGINT' ? 130 : signal === 'SIGTERM' ? 143 : code ?? 1;
});
