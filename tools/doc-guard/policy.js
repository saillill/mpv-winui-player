/**
 * Documentation write guard — the decision, with no Harness dependency.
 *
 * Everything here is a pure function of (tool name, arguments, session header,
 * filesystem), which is what makes it testable from the repository without
 * loading the plugin host. `index.js` only supplies the row config.
 *
 * ## Where the policy comes from
 *
 * A policy is found by walking UP from the path being written, not from the
 * session's cwd. That distinction is load-bearing: a delegated session started
 * in a parent directory (`C:\work`) can still write `C:\work\repo\docs\x.md`, and
 * a cwd-only lookup would miss exactly that call. Anchoring on the target means
 * the protection follows the file, wherever the session happens to stand.
 *
 * A shell command has no declared target, so its text is scanned for path-like
 * tokens and each one is resolved the same way. That is a heuristic and is
 * documented as one.
 * @module @mpvw/dsh-doc-guard/policy
 */

import { existsSync, readFileSync, statSync } from 'node:fs'
import { dirname, isAbsolute, join, relative, resolve } from 'node:path'

/** Host tools whose argument names one file the guard resolves exactly. */
export const PATH_ARGUMENT_TOOLS = { write: 'file_path', edit: 'file_path' }

/** Host tools whose free-form text the guard scans for a protected path. */
export const TEXT_ARGUMENT_TOOLS = {
  apply_patch: ['patch', 'input', 'text'],
  pwsh: ['command'],
  bash: ['command'],
}

export const ALL_TOOLS = [...Object.keys(PATH_ARGUMENT_TOOLS), ...Object.keys(TEXT_ARGUMENT_TOOLS)]

/** The file that marks a repository as opted in, relative to its root. */
export const POLICY_FILE = join('.dsh', 'doc-guard.json')

const CASE_INSENSITIVE = process.platform === 'win32'

function comparable(value) {
  const normalised = value.split('\\').join('/')
  return CASE_INSENSITIVE ? normalised.toLowerCase() : normalised
}

function escapeRegExp(value) {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
}

function isUnder(target, root) {
  const t = comparable(target)
  const r = comparable(root)
  return t === r || t.startsWith(r.endsWith('/') ? r : r + '/')
}

/**
 * Normalise a parsed policy file.
 * @param root - the directory that holds the policy file.
 * @param raw - parsed JSON.
 * @param fallbackRoots - roots used when the file omits them.
 * @param fallbackPresets - exempt preset ids used when the file omits them.
 * @returns the normalised policy.
 */
export function normalisePolicy(root, raw, fallbackRoots, fallbackPresets) {
  const roots = Array.isArray(raw.protectedRoots) ? raw.protectedRoots : fallbackRoots
  return {
    root: resolve(root),
    protectedRoots: roots.map((entry) => resolve(root, entry)),
    protectedFiles: (raw.protectedFiles ?? []).map((entry) => resolve(root, entry)),
    exemptPresets: raw.exemptPresets ?? fallbackPresets,
    tools: raw.tools ?? ALL_TOOLS,
  }
}

/**
 * Read one policy file.
 * @param root - the directory that holds it.
 * @param fallbackRoots - roots used when the file omits them.
 * @param fallbackPresets - exempt preset ids used when the file omits them.
 * @returns the normalised policy, or undefined when the file is absent.
 * @throws when the file exists but cannot be parsed — a malformed policy must
 *   deny rather than silently switch the guard off for that repository.
 */
export function readPolicy(root, fallbackRoots, fallbackPresets) {
  const file = join(root, POLICY_FILE)
  if (!existsSync(file)) return undefined
  let raw
  try {
    raw = JSON.parse(readFileSync(file, 'utf8'))
  } catch (error) {
    throw new Error(`cannot parse ${file}: ${error.message}`)
  }
  return normalisePolicy(root, raw, fallbackRoots, fallbackPresets)
}

/**
 * The nearest policy governing a path: walk up from it until a policy file is
 * found, then stop. The nearest one wins, so a nested repository's policy is
 * not overridden by an ancestor's.
 * @param start - an absolute file or directory path.
 * @param fallbackRoots - roots used when the file omits them.
 * @param fallbackPresets - exempt preset ids used when the file omits them.
 * @returns the policy, or undefined when no ancestor has opted in.
 */
export function policyForPath(start, fallbackRoots, fallbackPresets) {
  let dir = resolve(start)
  // A file path starts the search at its own directory; a directory path starts
  // at itself, so that `<repo>/docs` still finds `<repo>/.dsh/doc-guard.json`.
  try {
    if (!statSync(dir).isDirectory()) dir = dirname(dir)
  } catch {
    // The target does not exist yet, which is normal for `write`. Treat the
    // last segment as a filename unless it is spelled like a directory.
    if (!/[\\/]$/.test(start)) dir = dirname(dir)
  }
  while (true) {
    const policy = readPolicy(dir, fallbackRoots, fallbackPresets)
    if (policy !== undefined) return policy
    const parent = dirname(dir)
    if (parent === dir) return undefined
    dir = parent
  }
}

/** Whether this call runs inside a delegated session rather than a root one. */
export function isDelegated(header) {
  if (header === undefined) return false
  if (header.origin === 'subagent') return true
  return typeof header.delegationDepth === 'number' && header.delegationDepth > 0
}

/** Whether a policy claims this absolute path. */
export function policyProtects(policy, absolute) {
  if (policy.protectedFiles.some((file) => comparable(file) === comparable(absolute))) return true
  return policy.protectedRoots.some((root) => isUnder(absolute, root))
}

/**
 * Path-like tokens in a shell command, resolved against the session cwd.
 * Deliberately loose: a token that is not a real path simply resolves to
 * nothing and finds no policy.
 *
 * The leading-`.` strip matters. `./docs` is relative to the cwd, but a strip
 * that leaves `/docs` and then asks `isAbsolute` resolves it to the drive root
 * — which is a different tree that no policy protects, so the command would
 * pass. Only strip `./` together with the slash it introduces.
 * @param text - the command text.
 * @param cwd - the session working directory.
 * @returns absolute candidate paths, de-duplicated.
 */
export function pathTokens(text, cwd) {
  const out = new Set()
  for (const match of text.matchAll(/[A-Za-z0-9_.:\\/~-]*[\\/][A-Za-z0-9_.:\\/~-]*/g)) {
    const token = match[0]
      .replace(/^(?:\.\.[\\/])+/, '')
      .replace(/^\.[\\/]/, '')
      .replace(/[.,;:]+$/, '')
    if (token === '' || token.length < 2) continue
    if (/^[a-z]+:\/\//i.test(token)) continue
    out.add(isAbsolute(token) ? resolve(token) : resolve(cwd, token))
  }
  return [...out]
}

/**
 * The protected path a call would touch, or undefined.
 * @param toolName - dispatch tool name.
 * @param args - parsed arguments.
 * @param cwd - the calling session's working directory.
 * @param fallbacks - `{ roots, presets }` used when a policy file omits them.
 * @returns the offending path, for the denial message.
 */
export function offendingTarget(toolName, args, cwd, fallbacks) {
  const pathArgument = PATH_ARGUMENT_TOOLS[toolName]
  if (pathArgument !== undefined) {
    const value = args?.[pathArgument]
    if (typeof value !== 'string' || value.trim() === '') return undefined
    const absolute = resolve(cwd, value)
    const policy = policyForPath(absolute, fallbacks.roots, fallbacks.presets)
    if (policy === undefined) return undefined
    return policyProtects(policy, absolute) ? value : undefined
  }

  const textArguments = TEXT_ARGUMENT_TOOLS[toolName]
  if (textArguments === undefined) return undefined
  const text = textArguments
    .map((key) => (typeof args?.[key] === 'string' ? args[key] : ''))
    .join('\n')
  if (text === '') return undefined

  // A shell command declares no target, so every path-like token is checked
  // against the policy that governs it. `Remove-Item repo/docs/x.md` is caught
  // even when the session stands outside that repository.
  for (const candidate of pathTokens(text, cwd)) {
    const policy = policyForPath(candidate, fallbacks.roots, fallbacks.presets)
    if (policy === undefined) continue
    if (policyProtects(policy, candidate)) {
      return relative(policy.root, candidate).split('\\').join('/')
    }
  }

  // Fall back to naming: a command can mention a protected root without any
  // token resolving (a glob, a variable, a string built at runtime). The cwd's
  // own policy is the only one that can be checked here.
  const cwdPolicy = policyForPath(cwd, fallbacks.roots, fallbacks.presets)
  if (cwdPolicy === undefined) return undefined
  for (const root of cwdPolicy.protectedRoots) {
    const rel = relative(cwdPolicy.root, root).split('\\').join('/')
    const pattern = new RegExp(`(?:^|[^A-Za-z0-9_.-])${escapeRegExp(rel)}(?:[^A-Za-z0-9_-]|$)`, 'i')
    if (pattern.test(text)) return rel
  }
  return undefined
}

/**
 * The denial message for a call, or undefined when the call may proceed.
 * @param execution - `{ name, arguments, agent }` as the tools registry supplies it.
 * @param options - `{ fallbackRoots, fallbackPresets }` from the row config.
 * @returns the model-facing denial reason, or undefined.
 */
export function denialFor(execution, options) {
  const header = execution?.agent?.session?.header
  const cwd = header?.cwd
  if (cwd === undefined) return undefined
  if (!isDelegated(header)) return undefined

  const fallbacks = { roots: options.fallbackRoots, presets: options.fallbackPresets }
  let target
  try {
    target = offendingTarget(execution.name, execution.arguments, cwd, fallbacks)
  } catch (error) {
    return `doc-guard: ${error.message}`
  }
  if (target === undefined) return undefined
  if (fallbacks.presets.includes(header.agentPreset)) return undefined

  return `doc-guard: \`${execution.name}\` targets the documentation tree (${target}). `
    + 'A delegated session may not edit documentation. Return the proposed change to the '
    + 'delegating agent, which decides whether it lands and dispatches a documentation-writing '
    + 'subagent (agent preset `docs-writer`) to apply it.'
}
