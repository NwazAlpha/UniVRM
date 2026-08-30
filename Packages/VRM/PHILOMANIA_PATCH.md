# Philomania UniVRM compatibility fork (draft)

This checkout is a local, uncommitted fork of upstream UniVRM `v0.131.0` at
`3b99078d26b362733ad9bf463f98c83b8a1b4c9f`. It is retained only for the
compatibility-gate phase; it does not claim an upstream branch, pull request, or
remote commit.

The bounded patch adds an explicit VRM-0 spring-bone component-placement policy,
retains the source spring-group index for deterministic export, validates all
placement and reference inputs before mutation, and preserves placement and
runtime fields during bone normalization. Existing callers keep the historical
`Secondary` placement through default-compatible overloads; callers that need
the alternative behavior opt in explicitly.

Before this fork can replace the project's direct upstream package pin, the
changes must be reviewed against upstream, assigned an approved upstream or
maintained-fork commit, and recorded in the project's third-party ledger. No
such remote prerequisite is asserted by this draft.
