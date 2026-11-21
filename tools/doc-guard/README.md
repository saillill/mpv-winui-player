# doc-guard

Two DSH bundles that make "a subagent may not edit the documentation tree" an
enforced rule instead of a convention.

| Bundle | What it contributes |
|---|---|
| `tools/doc-guard/` | The `doc-guard` Host plugin: one monotonic `ctx.tools.guard` that denies a delegated session's write into a protected documentation root. |
| `tools/doc-guard/preset/` | The `docs-writer` agent preset: the only delegated identity the guard exempts. |

Both are installed into the **profile**, because a DSH profile is the only place
a bundle or an agent preset can be mounted. That is why the guard is inert
without a policy file: the profile-wide install must not constrain unrelated
repositories.

## The policy file

A repository opts in by committing `.dsh/doc-guard.json`:

```json
{
  "protectedRoots": ["docs", "specs"],
  "protectedFiles": ["AGENTS.md", "CONTEXT.md"],
  "exemptPresets": ["docs-writer"],
  "tools": ["write", "edit", "apply_patch", "pwsh", "bash"]
}
```

Every field is optional; the defaults are the values above. Roots and files are
resolved against the calling session's immutable `cwd`, which a subagent inherits
from its creator, so the same profile install covers every repository that has
its own policy file and touches none that do not.

A malformed policy denies rather than disappearing: silently falling back to "no
policy" would switch the guard off for exactly the repository that asked for it.

## What the guard decides

| Condition | Result |
|---|---|
| The session has no `cwd` | allow — there is no workspace to protect |
| The session is a root session (`delegationDepth` absent or 0, no `origin: subagent`) | allow — this is the delegating agent |
| No policy file at `<cwd>/.dsh/doc-guard.json` | allow — the repository has not opted in |
| The tool is not in `tools` | allow |
| `session.header.agentPreset` is in `exemptPresets` | allow — this is the documentation seat |
| A `write`/`edit` path resolves under a protected root or names a protected file | **deny** |
| A `pwsh`/`bash`/`apply_patch` text mentions a protected path | **deny** |

`session.header.agentPreset` and `session.header.delegationDepth` are durable
session metadata written by the subagent runtime when the child is composed, so a
subagent cannot acquire the exempt identity by claiming it in a prompt.

## Why a guard and not a hook

`ctx.tools.guard` is a *monotonic* pre-dispatch denial: its return type has no
"allow" branch, so a guard can only remove permission, and listener ordering can
never turn its denial back into an allowance. It runs after `tools/pre-execute`
policy and approval, so an approved call is still denied here. A `tools/pre-execute`
listener could be ordered around; a guard cannot.

## Known limits

- **Shell commands are matched on text.** The file tools are exact (a declared
  path argument). A shell command is a heuristic: an obfuscated command that never
  spells the protected root is not caught. The guard raises the cost of the
  mistake it is written against — a subagent helpfully "fixing" a document it was
  told to read — and is not an OS sandbox.
- **Only the `spawn` provider can compose the exempt preset.** The `fork`
  provider reports `capabilities.agentPreset: false`, so a documentation seat is
  always spawned. That matches the job: a documentation writer needs the rules,
  not the parent's conversation.
- **The guard does not cover a subagent that runs a nested subagent.** Depth
  beyond the first level is governed by the same header fields, so the rule
  holds, but each level is a separate session with its own header.

## Verify

```powershell
# The decision function, both directions, without loading the plugin host.
$env:ELECTRON_RUN_AS_NODE = '1'
& "$env:DSH_NODE_EXECUTABLE" tools\doc-guard\selftest.mjs
```

The self-test covers 16 decision cases, 5 identity cases and 6 end-to-end cases
over a real policy file, including the malformed-policy path.
