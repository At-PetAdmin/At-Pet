// Resolve the SDK beside the existing server, without installing another copy.
import { createRequire } from "node:module";
import { fileURLToPath, pathToFileURL } from "node:url";
import assert from "node:assert/strict";

const server = new URL("../../integrations/at-pet-mcp/server.mjs", import.meta.url);
const resolve = createRequire(server).resolve;
const sdk = module => import(pathToFileURL(resolve("@modelcontextprotocol/sdk/client/" + module)));
const { Client } = await sdk("index.js");
const { StdioClientTransport } = await sdk("stdio.js");
const client = new Client({ name: "at-pet-v2-test", version: "1" });
try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(server)],
    env: {
      AT_PET_URL: process.env.AT_PET_URL,
      AT_PET_CREDENTIALS: process.env.AT_PET_CREDENTIALS,
      AT_PET_AGENT_APP: "external"
    }
  }));
  const health = await client.callTool({ name: "check_at_pet_connection", arguments: {} });
  assert.ok(!health.isError);
  const event = await client.callTool({ name: "report_agent_event",
    arguments: { event: "tool_start", sessionId: "mcp-real", toolName: "Read" } });
  assert.ok(!event.isError);
} finally {
  await client.close();
}
