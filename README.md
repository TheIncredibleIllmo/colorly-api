# colorly-api

Backend, database and infrastructure for Colorly. Design docs: [docs/README.md](docs/README.md).

## Running locally

Needs the .NET 10 SDK, Docker and Azure Functions Core Tools (`npm i -g azure-functions-core-tools@4`, or Homebrew).

```bash
dotnet run --project Colorly.AppHost
```

This starts SQL Server, the Service Bus and storage emulators, the API and the Functions app. No Azure account is needed. The emulators run under Microsoft's license terms.

## Contributing

Work on a feature branch and open a pull request; do not commit to `main`. After cloning, enable the hook that rejects pushes to `main`:

```bash
git config core.hooksPath .githooks
```
