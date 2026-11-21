/**
 * Self-test for the doc-guard decision function.
 *
 * Run it with the harness's own Node runtime, which is the one that can read
 * the ASAR the plugin is installed into:
 *
 *   $env:ELECTRON_RUN_AS_NODE = '1'; & $env:DSH_NODE_EXECUTABLE tools/doc-guard/selftest.mjs
 *
 * The cases are the shapes the guard exists for, in both directions: a
 * delegated session denied on a document, and everything else allowed. A guard
 * that only ever denies is as broken as one that only ever allows, and neither
 * failure is visible from the app.
 *
 * The policy is found by walking up from the TARGET, not from the session cwd.
 * The `outside` cases below are the ones that proved it: a session standing in
 * a parent directory still reaches the child repository's documentation.
 */
import assert from 'node:assert/strict'
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import {
  denialFor,
  isDelegated,
  offendingTarget,
  pathTokens,
  policyForPath,
  policyProtects,
} from './policy.js'

const fallbacks = { roots: ['docs', 'specs'], presets: ['docs-writer'] }
const options = { fallbackRoots: fallbacks.roots, fallbackPresets: fallbacks.presets }
let passed = 0
const ok = (label, condition) => {
  assert.ok(condition, label)
  passed += 1
}

// --- the whole guard, over a real on-disk repository layout ----------------
const outer = mkdtempSync(join(tmpdir(), 'doc-guard-'))
const repo = join(outer, 'repo')
mkdirSync(join(repo, 'docs'), { recursive: true })
mkdirSync(join(repo, 'specs'), { recursive: true })
mkdirSync(join(repo, 'src'), { recursive: true })
mkdirSync(join(repo, '.dsh'), { recursive: true })
writeFileSync(
  join(repo, '.dsh', 'doc-guard.json'),
  JSON.stringify({ protectedRoots: ['docs', 'specs'], protectedFiles: ['AGENTS.md'] }),
)
writeFileSync(join(repo, 'AGENTS.md'), '# rules\n')

const call = (header, name, args) =>
  denialFor({ name, arguments: args, agent: { session: { header } } }, options)
const delegatedIn = (cwd) => ({ cwd, delegationDepth: 1 })

try {
  // --- denied: a delegated session reaching into the documentation tree ---
  const denied = [
    ['write', { file_path: 'docs/architecture.md' }, 'docs/architecture.md'],
    ['write', { file_path: 'docs\\architecture.md' }, 'docs\\architecture.md'],
    ['write', { file_path: './docs/sub/new.md' }, './docs/sub/new.md'],
    ['edit', { file_path: 'specs/001-x/spec.md' }, 'specs/001-x/spec.md'],
    ['write', { file_path: 'AGENTS.md' }, 'AGENTS.md'],
    ['pwsh', { command: 'git rm docs/history-filtering-log.md' }, 'docs/history-filtering-log.md'],
    ['pwsh', { command: 'Remove-Item -Recurse docs' }, 'docs'],
    ['apply_patch', { patch: '*** Update File: docs/motion.md' }, 'docs/motion.md'],
  ]
  for (const [tool, args, expected] of denied) {
    assert.match(
      call(delegatedIn(repo), tool, args) ?? '',
      /may not edit documentation/,
      `expected a denial for ${tool} ${JSON.stringify(args)}`,
    )
    passed += 1
  }

  // --- allowed: nothing here is the documentation tree ---
  const allowed = [
    ['write', { file_path: 'src/mpvw-app/App.xaml.cs' }],
    ['write', { file_path: 'docsx/not-docs.md' }],
    ['write', { file_path: 'mydocs/not-docs.md' }],
    ['edit', { file_path: 'README.md' }],
    ['pwsh', { command: 'git status' }],
    ['pwsh', { command: 'Get-Content src/App.xaml.cs' }],
    ['apply_patch', { patch: '*** Update File: src/App.xaml.cs' }],
    ['read', { file_path: 'docs/architecture.md' }],
  ]
  for (const [tool, args] of allowed) {
    assert.equal(call(delegatedIn(repo), tool, args), undefined, `expected an allowance for ${tool} ${JSON.stringify(args)}`)
    passed += 1
  }

  // --- the case that a cwd-anchored policy missed -------------------------
  // A session standing in the parent directory, writing into the child repo.
  assert.match(
    call(delegatedIn(outer), 'write', { file_path: join(repo, 'docs', 'x.md') }) ?? '',
    /may not edit documentation/,
    'an absolute write into a nested opted-in repo must be denied',
  )
  assert.match(
    call(delegatedIn(outer), 'pwsh', { command: `Remove-Item ${join(repo, 'docs', 'x.md')}` }) ?? '',
    /may not edit documentation/,
    'a shell delete in a nested opted-in repo must be denied',
  )
  passed += 2

  // --- identity: the guard is a subagent rule, not a repository lock ------
  ok('no header is not delegated', isDelegated(undefined) === false)
  ok('a root session is not delegated', isDelegated({ cwd: repo }) === false)
  ok('depth 0 is a root session', isDelegated({ cwd: repo, delegationDepth: 0 }) === false)
  ok('depth 1 is delegated', isDelegated({ cwd: repo, delegationDepth: 1 }) === true)
  ok('origin subagent is delegated', isDelegated({ cwd: repo, origin: 'subagent' }) === true)
  assert.equal(call({ cwd: repo }, 'write', { file_path: 'docs/a.md' }), undefined, 'the delegating session may still write docs')
  passed += 1

  // --- the docs-writer seat is the exemption ------------------------------
  assert.equal(
    call({ cwd: repo, delegationDepth: 1, agentPreset: 'docs-writer' }, 'write', { file_path: 'docs/a.md' }),
    undefined,
    'the docs-writer preset is the exemption',
  )
  assert.match(
    call({ cwd: repo, delegationDepth: 1, agentPreset: 'standard' }, 'write', { file_path: 'docs/a.md' }) ?? '',
    /may not edit documentation/,
    'any other preset is not exempt',
  )
  passed += 2

  // --- a repository that never opted in is untouched ----------------------
  const plain = mkdtempSync(join(tmpdir(), 'doc-guard-plain-'))
  mkdirSync(join(plain, 'docs'), { recursive: true })
  assert.equal(call(delegatedIn(plain), 'write', { file_path: 'docs/a.md' }), undefined, 'no policy file means inert')
  rmSync(plain, { recursive: true, force: true })
  passed += 1

  // --- a malformed policy denies rather than disappearing -----------------
  const broken = mkdtempSync(join(tmpdir(), 'doc-guard-broken-'))
  mkdirSync(join(broken, '.dsh'), { recursive: true })
  writeFileSync(join(broken, '.dsh', 'doc-guard.json'), '{ not json')
  assert.match(
    call(delegatedIn(broken), 'write', { file_path: 'src/a.cs' }) ?? '',
    /cannot parse/,
    'a malformed policy must fail loud',
  )
  rmSync(broken, { recursive: true, force: true })
  passed += 1

  // --- the pure helpers ---------------------------------------------------
  const policy = policyForPath(join(repo, 'docs', 'x.md'), fallbacks.roots, fallbacks.presets)
  ok('policyForPath finds the repository root', policy?.root === repo)
  ok('policyProtects matches a nested document', policyProtects(policy, join(repo, 'docs', 'deep', 'x.md')))
  ok('policyProtects rejects a lookalike directory', !policyProtects(policy, join(repo, 'docsx', 'x.md')))
  const tokens = pathTokens('git rm -r ./docs && echo done', repo)
  ok('pathTokens resolves a relative path', tokens.includes(join(repo, 'docs')))
  ok(
    'pathTokens does not resolve ./docs to a drive root',
    !tokens.includes(join(repo, '..', 'docs')),
  )
} finally {
  rmSync(outer, { recursive: true, force: true })
}

console.log(`doc-guard selftest: ${passed} assertion(s) passed`)
