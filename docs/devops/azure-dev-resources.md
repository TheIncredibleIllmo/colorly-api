# Azure `dev` resources created by hand

These exist before Terraform does (`infra/terraform/environments/dev` is merged in `#53`, not yet applied in Azure). When the `dev` Terraform environment runs, it uses `colorly-dev` (data sources / existing `colorly-docint-dev`); the free tier makes recreating cost nothing. Environments: [environments.md](environments.md).

| Resource | Name | Where | Why |
|---|---|---|---|
| Resource group | `colorly-dev` | eastus | Holds the app's dev resources |
| Document Intelligence | `colorly-docint-dev` | eastus, SKU F0 (free) | "Read code" in Existences: `POST /api/v1/paints/identify` ([existences.md](../architecture/existences.md)) |
| Resource group | `colorly-identity-dev` | unitedstates | Holds the Entra External ID `dev` CIAM directory (`colorlydev.onmicrosoft.com`) |

All carry the tags `app=colorly` and `env=dev`.

## Document Intelligence

Created on 2026-12-17 with the Azure CLI (the `Microsoft.CognitiveServices` provider had to be registered first):

```bash
az provider register -n Microsoft.CognitiveServices --wait
az group create -n colorly-dev -l eastus --tags app=colorly env=dev
az cognitiveservices account create -g colorly-dev -n colorly-docint-dev -l eastus \
  --kind FormRecognizer --sku F0 --custom-domain colorly-docint-dev --tags app=colorly env=dev --yes

# Keys off: only Entra identities can call it
az resource update --ids "$(az cognitiveservices account show -g colorly-dev -n colorly-docint-dev --query id -o tsv)" \
  --set properties.disableLocalAuth=true

# Let your own account read photos with `az login`
az role assignment create --assignee-object-id "$(az ad signed-in-user show --query id -o tsv)" \
  --assignee-principal-type User --role "Cognitive Services User" \
  --scope "$(az cognitiveservices account show -g colorly-dev -n colorly-docint-dev --query id -o tsv)"
```

- **One F0 per subscription per region.** Another developer needs the role, not another resource.
- **No key exists to leak.** The API signs in with `DefaultAzureCredential`: your `az login` on a laptop, the App Service's Managed Identity once deployed (that identity needs the same **Cognitive Services User** role). In Development the Managed Identity and Workload Identity sources are left out (`DocumentIntelligenceTextReader.LocalCredential()`): on a laptop `DefaultAzureCredential` would stop at the Managed Identity probe, retry for about three minutes and fail without ever trying `az login`, so "Read code" answered "Could not look that up".
- **Local setting.** The endpoint goes in user secrets, not in git:

  ```bash
  dotnet user-secrets set "DocumentIntelligence:Endpoint" "$(az cognitiveservices account show -g colorly-dev -n colorly-docint-dev --query properties.endpoint -o tsv)" --project Colorly.Api
  ```

  Without it the API still runs; `POST /paints/identify` answers 503, and barcode and manual lookup work.
- **Check it works** (reads one photo through the real resource; skipped unless both variables are set):

  ```bash
  COLORLY_DOCINT_ENDPOINT=<the endpoint> COLORLY_DOCINT_PHOTO=<a photo of a printed code> COLORLY_DOCINT_CODE=<the code on it, default 70.951> \
    dotnet test --project tests/Colorly.Api.IntegrationTests --filter-method '*real_reader*'
  ```

Measured on 2026-12-17 from a laptop: about 2 seconds to read a label photo after the first call; the first call also signs in.
