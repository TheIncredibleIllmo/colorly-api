# Azure `dev` resources created by hand

These exist before Terraform does. When the `dev` Terraform environment lands, import them or delete and recreate them; the free tier makes recreating cost nothing. Environments: [environments.md](environments.md).

| Resource | Name | Where | Why |
|---|---|---|---|
| Resource group | `colorlyb-dev` | eastus | Holds the app's dev resources. Identity has its own group, `colorlyb-identity-dev` |
| Document Intelligence | `colorlyb-docint-dev` | eastus, SKU F0 (free) | "Read code" in Existences: `POST /api/v1/paints/identify` ([existences.md](../architecture/existences.md)) |

All carry the tags `app=colorlyb` and `env=dev`.

## Document Intelligence

Created on 2026-12-17 with the Azure CLI (the `Microsoft.CognitiveServices` provider had to be registered first):

```bash
az provider register -n Microsoft.CognitiveServices --wait
az group create -n colorlyb-dev -l eastus --tags app=colorlyb env=dev
az cognitiveservices account create -g colorlyb-dev -n colorlyb-docint-dev -l eastus \
  --kind FormRecognizer --sku F0 --custom-domain colorlyb-docint-dev --tags app=colorlyb env=dev --yes

# Keys off: only Entra identities can call it
az resource update --ids "$(az cognitiveservices account show -g colorlyb-dev -n colorlyb-docint-dev --query id -o tsv)" \
  --set properties.disableLocalAuth=true

# Let your own account read photos with `az login`
az role assignment create --assignee-object-id "$(az ad signed-in-user show --query id -o tsv)" \
  --assignee-principal-type User --role "Cognitive Services User" \
  --scope "$(az cognitiveservices account show -g colorlyb-dev -n colorlyb-docint-dev --query id -o tsv)"
```

- **One F0 per subscription per region.** Another developer needs the role, not another resource.
- **No key exists to leak.** The API signs in with `DefaultAzureCredential`: your `az login` on a laptop, the App Service's Managed Identity once deployed (that identity needs the same **Cognitive Services User** role).
- **Local setting.** The endpoint goes in user secrets, not in git:

  ```bash
  dotnet user-secrets set "DocumentIntelligence:Endpoint" "$(az cognitiveservices account show -g colorlyb-dev -n colorlyb-docint-dev --query properties.endpoint -o tsv)" --project Colorlyb.Api
  ```

  Without it the API still runs; `POST /paints/identify` answers 503, and barcode and manual lookup work.
- **Check it works** (reads one photo through the real resource; skipped unless both variables are set):

  ```bash
  COLORLYB_DOCINT_ENDPOINT=<the endpoint> COLORLYB_DOCINT_PHOTO=<a photo of a printed code> \
    dotnet test --project tests/Colorlyb.Api.IntegrationTests --filter-method '*real_reader*'
  ```

Measured on 2026-12-17 from a laptop: about 2 seconds to read a label photo after the first call; the first call also signs in.
