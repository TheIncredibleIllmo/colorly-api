# colorlyb-api

Backend, database and infrastructure for Colorlyb. Design docs: [docs/README.md](docs/README.md).

## Running locally

Needs the .NET 10 SDK 10.0.400 or newer (`global.json` pins it; the C# Dev Kit also refuses an older one), Docker and Azure Functions Core Tools (`npm i -g azure-functions-core-tools@4`, or Homebrew).

```bash
dotnet run --project Colorlyb.AppHost
```

This starts SQL Server, the Service Bus and storage emulators, the API and the Functions app. No Azure account is needed to run it or to read the catalog. The emulators run under Microsoft's license terms.

## Signing in

Admin routes need a user of the dev Entra tenant with the `Admin` role. First put the tenant settings in user secrets; they are not committed ([the commands](docs/auth/authentication-strategy.md#the-dev-tenant-as-built)). Then open Scalar at <http://localhost:15180/scalar/>, choose **Authorize** and sign up. Then, once, someone with access to the tenant runs:

```bash
az login
./scripts/grant-admin.sh <the email you signed up with>
```

Authorize again to get a token that carries the role. Details: [authentication-strategy.md](docs/auth/authentication-strategy.md#the-dev-tenant-as-built).

Role changes and account deletion from the API go through Microsoft Graph. To try them, someone who may grant admin consent in the dev tenant runs `./scripts/setup-graph.sh` once: it creates the Graph app registration and puts its settings and a client secret in your user secrets. Without it those routes answer 503 and the rest works.

## Reading a code from a photo

`POST /api/v1/paints/identify` reads text with Azure AI Document Intelligence. It needs the dev resource and your `az login` identity with the **Cognitive Services User** role on it; without them the route answers 503 and everything else works. Setup and the commands: [docs/devops/azure-dev-resources.md](docs/devops/azure-dev-resources.md).

## Contributing

Work on a feature branch and open a pull request; do not commit to `main`. After cloning, enable the hook that rejects pushes to `main`:

```bash
git config core.hooksPath .githooks
```
