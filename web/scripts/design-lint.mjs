// Scans the site's pages with Impeccable's `detect --cdp` (#2733): starts a
// headless Chromium with a DevTools port, opens each page in its own tab, waits
// for the page's real content, runs `detect --cdp` against that tab, and prints
// the findings as GitHub annotations plus a summary table.
//
//   node scripts/design-lint.mjs <base-url>
//
// Env: CHROME_BIN (browser binary), IMPECCABLE (detect launcher command, e.g.
// `npx --yes impeccable@4.13.2`), CDP_PORT (default 9222), GITHUB_STEP_SUMMARY.
// Exit 0 when every page was scanned, findings or not; 1 when a page could not
// be loaded or scanned, so a broken job reads differently from a noisy one.
import { spawn, spawnSync } from 'node:child_process'
import { appendFileSync, mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const PAGES = [
  '/',
  '/champions',
  '/champions/tierlist',
  '/champions/ahri',
  '/matchup',
  '/truemains',
  '/truemains/Sheiden-1234',
  '/about',
  '/download',
  '/this-page-does-not-exist',
]

const READY_TIMEOUT_MS = 90_000
const POLL_MS = 500
const STABLE_POLLS = 3

// A count of the page's elements once it rendered its content (hydrated Nuxt
// root with a <main>, fonts loaded, no skeleton or busy region left in the
// first viewport), -1 before. Sections below the fold load when scrolled to,
// and skeletons laid over an image (`absolute`) wait on the image's own
// download, which a CDN may never answer headless: neither holds the scan.
const READY_EXPRESSION = `(() => {
  if (document.readyState !== 'complete' || document.fonts.status !== 'loaded') return -1
  if (!document.querySelector('#__nuxt main')) return -1
  const loading = document.querySelectorAll('.animate-pulse:not(.absolute), [aria-busy="true"]:not(.absolute)')
  if ([...loading].some(element => element.getBoundingClientRect().top < innerHeight)) return -1
  return document.getElementsByTagName('*').length
})()`

const sleep = ms => new Promise(resolve => setTimeout(resolve, ms))

async function devtools(port, path, method = 'GET') {
  const response = await fetch(`http://127.0.0.1:${port}${path}`, { method })
  if (!response.ok) throw new Error(`DevTools ${method} ${path}: HTTP ${response.status}`)
  return response.headers.get('content-type')?.includes('json') ? response.json() : response.text()
}

async function waitForDevtools(port) {
  for (let i = 0; i < 60; i++) {
    try {
      return await devtools(port, '/json/version')
    }
    catch {
      await sleep(POLL_MS)
    }
  }
  throw new Error(`no DevTools endpoint on port ${port}`)
}

// One Runtime.evaluate in flight at a time, which is all the readiness poll needs.
function evaluator(webSocketUrl) {
  const socket = new WebSocket(webSocketUrl)
  let id = 0
  let waiting = null
  socket.addEventListener('message', (event) => {
    const message = JSON.parse(event.data)
    if (waiting && message.id === waiting.id) waiting.resolve(message.result?.result?.value)
  })
  const opened = new Promise((resolve, reject) => {
    socket.addEventListener('open', resolve, { once: true })
    socket.addEventListener('error', reject, { once: true })
  })
  return {
    async evaluate(expression) {
      await opened
      const reply = new Promise((resolve) => {
        waiting = { id: ++id, resolve }
      })
      socket.send(JSON.stringify({ id, method: 'Runtime.evaluate', params: { expression, returnByValue: true } }))
      const value = await Promise.race([reply, sleep(5_000)])
      waiting = null
      return value
    },
    close: () => socket.close(),
  }
}

async function waitUntilReady(page) {
  const deadline = Date.now() + READY_TIMEOUT_MS
  let last = -1
  let stable = 0
  while (Date.now() < deadline) {
    const count = await page.evaluate(READY_EXPRESSION).catch(() => -1)
    stable = count > 0 && count === last ? stable + 1 : 0
    if (stable >= STABLE_POLLS) return true
    last = count
    await sleep(POLL_MS)
  }
  return false
}

function detect(launcher, port, url) {
  const [command, ...args] = launcher.split(/\s+/)
  const run = spawnSync(command, [...args, 'detect', '--json', '--cdp', String(port), '--target', url], { encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 })
  if (run.status !== 0 && run.status !== 2) {
    throw new Error(`detect exited ${run.status ?? run.signal}: ${(run.stderr || run.error?.message || '').trim()}`)
  }
  return JSON.parse(run.stdout || '[]')
}

const escapeData = text => String(text).replaceAll('%', '%25').replaceAll('\r', '%0D').replaceAll('\n', '%0A')
const escapeProperty = text => escapeData(text).replaceAll(':', '%3A').replaceAll(',', '%2C')
const LEVELS = { error: 'error', warning: 'warning' }
const pagesLabel = (pages, total) => (pages.size === total ? 'every page' : [...pages].join(', '))

function tally(results) {
  const byFinding = new Map()
  const byRule = new Map()
  for (const { path, findings } of results) {
    for (const finding of findings) {
      const key = `${finding.antipattern}\u0000${finding.snippet}`
      const entry = byFinding.get(key) ?? { finding, pages: new Set() }
      entry.pages.add(path)
      byFinding.set(key, entry)
      const row = byRule.get(finding.antipattern) ?? { name: finding.name, pages: new Set(), count: 0 }
      row.count++
      row.pages.add(path)
      byRule.set(finding.antipattern, row)
    }
  }
  return { byFinding, byRule }
}

function report(results) {
  const { byFinding, byRule } = tally(results)
  for (const { finding, pages } of byFinding.values()) {
    const level = LEVELS[finding.severity] ?? 'notice'
    const title = escapeProperty('Impeccable ' + finding.antipattern)
    const message = escapeData(finding.snippet + ' (' + pagesLabel(pages, results.length) + ')')
    console.log(`::${level} title=${title}::${message}`)
  }
  const total = results.reduce((sum, { findings }) => sum + findings.length, 0)
  const lines = ['### Design lint (Impeccable detect)', '', `${total} finding(s), ${byFinding.size} distinct, on ${results.length} page(s).`, '']
  if (byRule.size) {
    lines.push('| Rule | Findings | Pages |', '| ---- | -------: | ----- |')
    for (const [rule, row] of [...byRule].sort((a, b) => b[1].count - a[1].count)) {
      lines.push(`| \`${rule}\` ${row.name} | ${row.count} | ${pagesLabel(row.pages, results.length)} |`)
    }
  }
  const summary = lines.join('\n') + '\n'
  console.log(summary)
  if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, summary)
}

async function main() {
  const base = (process.argv[2] ?? '').replace(/\/$/, '')
  const chrome = process.env.CHROME_BIN
  const launcher = process.env.IMPECCABLE ?? 'npx --yes impeccable'
  const port = Number(process.env.CDP_PORT ?? 9222)
  if (!base || !chrome) throw new Error('usage: CHROME_BIN=<chrome> node scripts/design-lint.mjs <base-url>')

  const profile = mkdtempSync(join(tmpdir(), 'design-lint-'))
  const browser = spawn(chrome, [
    '--headless=new', '--no-sandbox', '--disable-dev-shm-usage', '--no-first-run', '--no-default-browser-check',
    '--hide-scrollbars', '--window-size=1280,800', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, 'about:blank',
  ], { stdio: 'ignore' })
  const results = []
  let failures = 0
  try {
    await waitForDevtools(port)
    for (const path of PAGES) {
      const url = `${base}${path}`
      const tab = await devtools(port, `/json/new?${encodeURI(url)}`, 'PUT')
      const page = evaluator(tab.webSocketDebuggerUrl)
      try {
        if (!(await waitUntilReady(page))) console.log(`::warning title=Design lint::${path} did not settle within ${READY_TIMEOUT_MS / 1000}s; scanned as is`)
        const findings = detect(launcher, port, url)
        console.log(`${path}: ${findings.length} finding(s)`)
        results.push({ path, findings })
      }
      catch (error) {
        failures++
        console.log(`::error title=Design lint::${escapeData(`${path} could not be scanned: ${error.message}`)}`)
      }
      finally {
        page.close()
        await devtools(port, `/json/close/${tab.id}`).catch(() => {})
      }
    }
  }
  finally {
    const exited = new Promise(resolve => browser.once('exit', resolve))
    browser.kill()
    await Promise.race([exited, sleep(10_000)])
    rmSync(profile, { recursive: true, force: true, maxRetries: 5 })
  }
  report(results)
  return failures ? 1 : 0
}

try {
  process.exitCode = await main()
}
catch (error) {
  console.log(`::error title=Design lint::${escapeData(error.message)}`)
  process.exitCode = 1
}
