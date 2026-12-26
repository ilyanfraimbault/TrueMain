// Relays MCP messages between stdio and a stateless Streamable HTTP server, so the address and the
// key can come from a file or the environment. .mcp.json can only name environment variables.
import { createInterface } from 'node:readline'

const url = process.env.MCP_URL
const key = process.env.MCP_KEY
let protocolVersion

const write = message => process.stdout.write(`${JSON.stringify(message)}\n`)

function* messagesOf(body, contentType) {
  if (!contentType.includes('text/event-stream')) {
    if (body.trim()) yield JSON.parse(body)
    return
  }
  for (const event of body.split(/\r?\n\r?\n/)) {
    const data = event.split(/\r?\n/).filter(line => line.startsWith('data:')).map(line => line.slice(5).trimStart())
    if (data.join('')) yield JSON.parse(data.join('\n'))
  }
}

async function relay(line) {
  const message = JSON.parse(line)
  try {
    const response = await fetch(url, {
      method: 'POST',
      headers: {
        'authorization': `Bearer ${key}`,
        'content-type': 'application/json',
        'accept': 'application/json, text/event-stream',
        ...(protocolVersion && { 'mcp-protocol-version': protocolVersion })
      },
      body: line,
      signal: AbortSignal.timeout(90_000)
    })
    const body = await response.text()
    if (!response.ok) throw new Error(`the endpoint answered ${response.status}`)
    for (const answer of messagesOf(body, response.headers.get('content-type') ?? '')) {
      protocolVersion = answer.result?.protocolVersion ?? protocolVersion
      write(answer)
    }
  }
  catch (error) {
    // The address stays out of the message: a session may quote it in public.
    const reason = error.cause?.code ?? error.message
    console.error(`mcp-http-bridge: ${reason}`)
    if (message.id !== undefined) write({ jsonrpc: '2.0', id: message.id, error: { code: -32000, message: reason } })
  }
}

const pending = new Set()
for await (const line of createInterface({ input: process.stdin })) {
  if (!line.trim()) continue
  const task = relay(line).finally(() => pending.delete(task))
  pending.add(task)
  // The first answer sets the protocol version every later request must carry.
  if (!protocolVersion) await task
}
await Promise.all(pending)
