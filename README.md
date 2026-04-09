# nerd-cosmos-cli

`nerd-cosmos-cli` is a .NET 10 command-line tool for guided Azure Cosmos DB workflows.

The CLI is now shaped to behave like an installable executable rather than just a project entry point:

- the published binary name is `cosmos`
- starting `cosmos` with no arguments opens an interactive guided workflow
- Homebrew tap assets are included so `azure-cli` and DMT can be installed alongside the CLI

The current implementation is intentionally focused on a strong first slice:

- Azure CLI-backed discovery of subscriptions, resource groups, Cosmos DB accounts, SQL databases, and containers.
- Guided source/target selection for a copy workflow.
- Interactive startup flow when no command is supplied.
- Planning for one container, specific containers, or all containers in a source database.
- Dry-run copy planning with safety checks around source/target identity, partition-key compatibility, target provisioning, and scope validation.
- JSON plan export for later execution and CI-oriented reuse.

The current implementation now supports guided planning plus opt-in execution through the native SDK path or DMT, while still keeping the default flow plan-first and review-oriented.

## Requirements

- .NET SDK `10.0.201` or later installed.
- Azure CLI installed and authenticated with `az login`.
- Azure permissions to enumerate subscriptions and Cosmos DB resources.

When installed through the included Homebrew formula, `azure-cli` is declared as a dependency and DMT is installed as a pinned companion binary.

## Project layout

```text
src/
  Nerd.Cosmos.Cli/     Command surface, guided UX, rendering
  Nerd.Cosmos.Core/    Shared models and dry-run planning
  Nerd.Cosmos.Azure/   Azure CLI discovery integration
tests/
  Nerd.Cosmos.Tests/   Planning tests
```

## Build and test

```bash
dotnet test nerd-cosmos-cli.slnx
dotnet build src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj
```

## Publish executable

The repository includes a publish helper for self-contained single-file builds.

```bash
./scripts/publish.sh osx-arm64
./scripts/publish.sh osx-x64
```

This produces a `cosmos` executable in `artifacts/<runtime>/`.

## Interactive startup

Running the CLI with no arguments starts an interactive experience:

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj --
```

By default, the interactive shell now runs in an alternate screen buffer, so the guided session behaves like a dedicated terminal UI and drops you back to a clean shell when you exit.

If you want the same workflow without alternate-screen behavior:

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- --alt-screen off
```

The startup flow currently:

- renders a Copilot-style welcome screen with session status and workspace context
- keeps the startup shell intentionally compact so the main actions stay above the fold on a normal terminal
- keeps the guided session inside an alternate screen buffer by default
- checks Azure CLI availability and login state
- opens a guided home shell instead of dropping straight into raw help text
- supports arrow-key navigation and `Enter` to run the highlighted home action
- supports real slash commands such as `/copy`, `/discover`, `/help`, `/status`, and `/exit`
- shows an in-shell bottom command line when entering slash-command mode instead of opening a modal prompt
- shows a persistent bottom status bar with current mode, selected subscription, and last action
- shows a footer bar with the available home-screen shortcuts
- guides you into a copy planning flow
- prompts for execution engine and safety behavior before running a live copy from the interactive shell
- includes resource discovery, session status, and quick-help entry points
- lets you select source and target Cosmos resources
- lets you choose a single container, specific containers, or all containers in a source database
- generates dry-run plans for the selected scope

When the CLI is started in a non-interactive environment, it now renders the same welcome/status screen and falls back to explicit command examples instead of crashing.

## Current commands

### Check Azure CLI context

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- discover status --output json
```

### List subscriptions

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- discover subscriptions
```

### List resource groups

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- discover resource-groups --subscription <subscription-id>
```

### List Cosmos DB accounts in a resource group

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- discover accounts --subscription <subscription-id> --resource-group <resource-group>
```

### List SQL databases

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- discover databases --subscription <subscription-id> --resource-group <resource-group> --account <account-name>
```

### List SQL containers

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- discover containers --subscription <subscription-id> --resource-group <resource-group> --account <account-name> --database <database-name>
```

### Guided copy planning

This command walks you through a source and target selection flow, then generates a dry-run plan.

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- copy guided
```

To execute immediately after planning:

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- copy guided --execute
```

To choose a specific execution engine:

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- copy guided --execute --engine native-sdk
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- copy guided --execute --engine dmt
```

When execution is enabled, the CLI now emits per-container progress lines and includes any generated artifact paths, such as DMT settings files, in the final execution report.

For multi-container planning:

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- copy guided \
  --subscription <subscription-id> \
  --source-resource-group <prod-rg> \
  --source-account <prod-account> \
  --source-database <db> \
  --target-resource-group <test-rg> \
  --target-account <test-account> \
  --target-database <db> \
  --all-containers \
  --save-plan ./plans/prod-to-test-all.json
```

Or specific containers:

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- copy guided \
  --subscription <subscription-id> \
  --source-resource-group <prod-rg> \
  --source-account <prod-account> \
  --source-database <db> \
  --target-resource-group <test-rg> \
  --target-account <test-account> \
  --target-database <db> \
  --containers orders,customers
```

You can also prefill parts of the selection:

```bash
dotnet run --project src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj -- copy guided \
  --subscription <subscription-id> \
  --source-resource-group <prod-rg> \
  --source-account <prod-account> \
  --source-database <db> \
  --source-container <container> \
  --target-resource-group <test-rg> \
  --target-account <test-account> \
  --scope full \
  --save-plan ./plans/prod-to-test.json
```

Supported scope values in the current planner:

- `full`
- `query`
- `partition-key`

Note: `query` and `partition-key` scope are currently single-container planning modes. Multi-container and all-container planning currently use `full` scope.

## Homebrew

The repository includes a Homebrew formula at `Formula/nerd-cosmos-cli.rb`.

Current approach:

- builds `cosmos` from this repository using `dotnet publish`
- installs `azure-cli` as a Homebrew dependency
- installs DMT `3.2.0` as a pinned companion binary named `dmt`

Typical tap-based usage would be:

```bash
brew tap janhjordie/nerd-cosmos-cli https://github.com/janhjordie/nerd-cosmos-cli
brew install --HEAD nerd-cosmos-cli
```

The formula is currently head-based. For a stable `brew install nerd-cosmos-cli` experience, the next step is to publish tagged releases for this repository and switch the formula from `head` to versioned release tarballs.

## What the planner validates today

- source and target are not the same container
- source and target partition key paths are compatible when the target exists
- query scope includes a SQL query
- partition-key scope includes a partition key value
- target provisioning is required when the destination container does not exist

## What is not implemented yet

- actual copy execution via the Cosmos .NET SDK bulk engine
- resumable job checkpoints
- DMT wrapper execution
- target database/container creation commands
- in-place patch/update workflows
- emulator-backed integration tests
- stable tagged Homebrew release packaging for this repo

## Recommended next slice

1. Add a native Cosmos SDK copy engine with full-container and query-filtered execution.
2. Add target database/container provisioning based on source metadata.
3. Persist plan files as resumable jobs.
4. Add a DMT adapter that can execute generated settings files against a local binary or Docker image.
5. Publish a tagged release and switch the Homebrew formula from `head` to stable versioned artifacts.