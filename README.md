# nerd-cosmos-cli

`nerd-cosmos-cli` is a .NET 10 command-line tool for guided Azure Cosmos DB workflows.

The current implementation is intentionally focused on a strong first slice:

- Azure CLI-backed discovery of subscriptions, resource groups, Cosmos DB accounts, SQL databases, and containers.
- Guided source/target selection for a copy workflow.
- Dry-run copy planning with safety checks around source/target identity, partition-key compatibility, target provisioning, and scope validation.
- JSON plan export for later execution and CI-oriented reuse.

The native SDK execution engine and DMT wrapper are planned next, but are not wired yet in this first implementation slice.

## Requirements

- .NET SDK `10.0.201` or later installed.
- Azure CLI installed and authenticated with `az login`.
- Azure permissions to enumerate subscriptions and Cosmos DB resources.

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

## Recommended next slice

1. Add a native Cosmos SDK copy engine with full-container and query-filtered execution.
2. Add target database/container provisioning based on source metadata.
3. Persist plan files as resumable jobs.
4. Add a DMT adapter that can execute generated settings files against a local binary or Docker image.