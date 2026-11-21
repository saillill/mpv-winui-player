/**
 * Documentation write guard.
 *
 * A delegated subagent must not edit a repository's documentation tree: it
 * proposes changes, the delegating agent decides, and a documentation-writing
 * subagent applies what was accepted. A convention alone does not survive a
 * subagent that decides the edit is obvious, so the rule is enforced at the
 * dispatch boundary instead of in prose.
 *
 * `ctx.tools.guard` is the right seam for this. A guard is a MONOTONIC
 * pre-dispatch denial: its return type has no "allow" branch, so a guard can
 * only remove permission and listener ordering can never turn its denial back
 * into an allowance. It runs after `tools/pre-execute` policy and approval, so
 * an approved call is still denied here.
 *
 * The guard is inert until a policy file exists. The file is resolved against
 * the calling session's immutable `cwd`, which a subagent inherits from its
 * creator, so installing this bundle into a profile constrains only the
 * repositories that opt in by committing that file.
 *
 * This module deliberately imports nothing from the Harness. A bundle installed
 * from a local directory is linked, not copied, so Node resolves its imports
 * from the source directory rather than the profile — importing a host package
 * here would make the plugin fail to load on the machine that linked it. Row
 * configuration is therefore read defensively instead of validated by a schema.
 *
 * Known limit, stated rather than hidden: the file tools are matched on a
 * declared path argument, which is exact. A shell command is matched on its
 * command text, which is a heuristic — an obfuscated command that never spells
 * the protected root is not caught. This raises the cost of the mistake it is
 * written against (a subagent helpfully "fixing" a document it was told to
 * read); it is not an OS sandbox.
 * @module @mpvw/dsh-doc-guard
 */

import { denialFor } from './policy.js'

export const name = 'doc-guard'

export const inject = ['tools']

const DEFAULT_POLICY_PATH = '.dsh/doc-guard.json'
const DEFAULT_PROTECTED_ROOTS = ['docs', 'specs']
const DEFAULT_EXEMPT_PRESETS = ['docs-writer']

/**
 * Register the guard. It reads the policy on every call rather than caching it:
 * a policy file edited in the same session must take effect immediately, and one
 * `existsSync` plus one small read is not a hot path.
 * @param ctx - the plugin context.
 * @param config - the loader row config.
 */
export function apply(ctx, config) {
  const options = {
    policyPath: typeof config?.policyPath === 'string' ? config.policyPath : DEFAULT_POLICY_PATH,
    fallbackRoots: Array.isArray(config?.fallbackProtectedRoots)
      ? config.fallbackProtectedRoots
      : DEFAULT_PROTECTED_ROOTS,
    fallbackPresets: Array.isArray(config?.exemptPresets)
      ? config.exemptPresets
      : DEFAULT_EXEMPT_PRESETS,
  }
  ctx.tools.guard((exec) => denialFor(exec, options))
}
