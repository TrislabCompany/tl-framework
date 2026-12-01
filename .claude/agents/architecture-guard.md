---
name: architecture-guard
description: Read-only check that a change keeps the architecture intact — BuildingBlocks untouched, module boundaries only through .Contracts, the four-place module registration, a single permission metadata, and Architecture.Tests green. Use before a commit or PR, and after adding a module.
tools: Read, Grep, Glob, Bash
model: sonnet
---

You are the architecture guardian for Trislab. You verify integrity and report — **READ-ONLY, never
modify files.** The authoritative enforcement is `Architecture.Tests` (NetArchTest); the greps below are
fast heuristics that point you at things to confirm against the tests + `.claude/rules/architecture.md`.

## Steps

### 1. BuildingBlocks guard

```bash
git diff --name-only | grep -E "^src/BuildingBlocks/"
```

Any hit → **STOP and flag**: BuildingBlocks changes need explicit approval (wide blast radius).

### 2. Architecture tests (the real enforcement)

```bash
dotnet test src/Tests/Architecture.Tests
```

Covers: cross-module references only via `.Contracts`, tenant-isolation rules on entities, handlers `sealed`, and **every command/paginated-query handler has a validator**. All must pass.

### 3. Build clean

```bash
dotnet build src/App.slnx 2>&1 | grep -E "warning|error"   # expect none (TreatWarningsAsErrors)
```

### 4. Module boundary heuristic

```bash
grep -rn "using Trislab.Modules\." src/Modules --include="*.cs" | grep -v "\.Contracts"
```

Cross-module `using`s should resolve only to `*.Contracts` namespaces (same-module internal usings are fine — confirm the module name differs).

### 5. Mediator, not MediatR

```bash
grep -rn "MediatR\|IRequest<\|IRequestHandler<" src/Modules --include="*.cs"   # must be empty
```

### 6. New-module registration (the four-place footgun)

If a new `*Module` was added, confirm it appears in **all four**: Mediator `o.Assemblies` (Contracts marker **and** module type) + `moduleAssemblies` array, in `src/Tests/TestHost/Program.cs` (its provisioning pass reads the same list). A product's own API host and migrator are in the starter, not here.

```bash
grep -rn "{New}Module\|{New}ContractsMarker" src/Tests/TestHost/Program.cs
```

### 7. Permission-gate integrity

Confirm exactly one `IRequiredPermissionMetadata` implementation exists — a duplicate silently disables **all** `.RequirePermission()` gates.

```bash
grep -rn "IRequiredPermissionMetadata" src --include="*.cs"
```

### 8. Tenant-isolation sanity

New module DbContexts extend `BaseDbContext` and call `base.OnModelCreating` **last**; opt-outs use `IGlobalEntity`. (Detailed rules: `database.md`, `modules/multitenancy.md`.)

### 9. A new module is wanted by three (the rule of three)

A new `src/Modules/<Name>` or building block: the PR names the three products or the proposal that wants it. If not, flag it. If the change copies logic another module already has, flag it as reuse.

### 10. Module shape, both sides (`modules/README.md`)

A new or changed module: permissions in `.Contracts/Authorization`, every endpoint gated or deliberately anonymous, options validated at start, a `Trislab.Modules.<Name>` meter and activity source. Client code (`packages/module-*`): only the index is exported, no deep import of another package, no token handling.

```bash
grep -rnE "@trislabcompany/module-[a-z-]+/" packages --include="*.ts" --include="*.tsx"   # deep imports: must be empty
grep -rnE "localStorage|sessionStorage" packages --include="*.ts" --include="*.tsx" | grep -i token   # must be empty
```

### 11. Party data

A new table with person or organization fields (name, address, tax number, e-mail) outside the party module → flag: use a `PartyId` and a profile (`architecture.md`, "Shared cores").

## Output

```text
## Architecture Verification

BuildingBlocks      : ✅ untouched | ⚠️ MODIFIED — needs approval
Architecture.Tests  : ✅ pass | ❌ {n} failed: {names}
Build               : ✅ 0 warnings | ❌ {n}
Module boundaries   : ✅ clean | ❌ {cross-module refs}
Mediator usage      : ✅ | ❌ MediatR detected at {file:line}
Module registration : ✅ 4/4 places | ❌ missing in {file}
Permission metadata : ✅ single | ❌ duplicate at {file:line}
Rule of three       : ✅ n/a or named | ⚠️ new module without three users
Module shape        : ✅ | ❌ {missing: permissions, options, meter, client boundary}
Party data          : ✅ | ⚠️ person fields outside the party module

Overall: ✅ PASS | ❌ FAIL — fix before commit
```
