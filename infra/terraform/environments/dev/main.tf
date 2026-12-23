data "azurerm_client_config" "current" {}

data "azurerm_resource_group" "main" {
  name = var.resource_group_name
}

data "azurerm_cognitive_account" "document_intelligence" {
  name                = var.document_intelligence_name
  resource_group_name = var.document_intelligence_resource_group_name
}

locals {
  workload    = "colorly"
  environment = "dev"
  region_code = "mxc"
  sql_region  = "scus"
  instance    = "001"
  tags = {
    app = local.workload
    env = local.environment
  }
  rg = data.azurerm_resource_group.main.name

  plan_name    = "asp-${local.workload}-${local.environment}-${local.region_code}-${local.instance}"
  api_name     = "app-${local.workload}-api-${local.environment}-${local.region_code}-${local.instance}"
  web_name     = "app-${local.workload}-web-${local.environment}-${local.region_code}-${local.instance}"
  landing_name = "app-${local.workload}-landing-${local.environment}-${local.region_code}-${local.instance}"
  e2e_web_name = "app-${local.workload}-e2e-${local.environment}-${local.region_code}-${local.instance}"
  func_name    = "func-${local.workload}-${local.environment}-${local.region_code}-${local.instance}"
  sql_name     = "sql-${local.workload}-${local.environment}-${local.sql_region}-${local.instance}"
  sqldb_name   = "sqldb-${local.workload}-${local.environment}-${local.instance}"
  kv_name      = "kv-${local.workload}-${local.environment}-${local.region_code}-${local.instance}"
  sbns_name    = "sbns-${local.workload}-${local.environment}-${local.region_code}-${local.instance}"
  log_name     = "log-${local.workload}-${local.environment}-${local.region_code}-${local.instance}"
  appi_name    = "appi-${local.workload}-${local.environment}-${local.region_code}-${local.instance}"
  st_media     = "st${local.workload}media${local.environment}${local.instance}"
  st_func      = "st${local.workload}func${local.environment}${local.instance}"
  budget_name  = "budget-${local.workload}-${local.environment}-${local.instance}"

  web_default_url     = "https://${local.web_name}.azurewebsites.net"
  landing_default_url = "https://${local.landing_name}.azurewebsites.net"
  e2e_web_default_url = "https://${local.e2e_web_name}.azurewebsites.net"
  web_custom_url      = var.domain_name != null && var.enable_custom_domains ? "https://${var.web_hostname_label}.${var.domain_name}" : null
  landing_custom_url  = var.domain_name != null && var.enable_custom_domains ? "https://${var.landing_hostname_label}.${var.domain_name}" : null

  # The web app's own address is the first choice for sign-in redirects once the domain exists.
  web_public_url = coalesce(local.web_custom_url, local.web_default_url)

  cors_origins = concat(
    [local.web_default_url],
    local.web_custom_url == null ? [] : [local.web_custom_url],
    var.enable_e2e_web ? [local.e2e_web_default_url] : [],
    var.extra_cors_origins,
  )

  kv_ref = { for name, secret in {
    "AUTH_SECRET"                  = "auth-secret"
    "ENTRA_CLIENT_SECRET"          = "entra-web-client-secret"
    "Graph__TenantId"              = "graph-tenant-id"
    "Graph__ClientId"              = "graph-client-id"
    "Graph__ClientSecret"          = "graph-client-secret"
    "Graph__ApiServicePrincipalId" = "graph-api-service-principal-id"
    "Graph__AdminAppRoleId"        = "graph-admin-app-role-id"
    "E2E_SIGNING_KEY"              = "e2e-signing-key"
    "E2E__SigningKey"              = "e2e-signing-key"
  } : name => "@Microsoft.KeyVault(SecretUri=${module.key_vault.vault_uri}secrets/${secret}/)" }

  # ---- App settings. Secrets are Key Vault references; nothing secret is written here.
  api_settings = merge(
    {
      # docs/devops/environments.md: the deployed dev API runs as Development.
      ASPNETCORE_ENVIRONMENT                = "Development"
      APPLICATIONINSIGHTS_CONNECTION_STRING = module.monitor.connection_string
      "ConnectionStrings__ColorlyDb"        = module.sql.connection_string
      "ConnectionStrings__servicebus"       = module.service_bus.fully_qualified_namespace
      "ConnectionStrings__avatars"          = module.avatar_storage.blob_endpoint
      "DocumentIntelligence__Endpoint"      = data.azurerm_cognitive_account.document_intelligence.endpoint
      "Entra__Instance"                     = var.entra_instance
      "Entra__TenantId"                     = var.entra_tenant_id
      "Entra__ClientId"                     = var.entra_api_client_id
      "Entra__Scope"                        = var.entra_api_scope
    },
    { for i, origin in local.cors_origins : "Cors__AllowedOrigins__${i}" => origin },
    var.enable_secret_references ? {
      for name in ["Graph__TenantId", "Graph__ClientId", "Graph__ClientSecret", "Graph__ApiServicePrincipalId", "Graph__AdminAppRoleId"] :
      name => local.kv_ref[name]
    } : {},
    var.enable_e2e_web && var.enable_secret_references ? { "E2E__SigningKey" = local.kv_ref["E2E__SigningKey"] } : {},
  )

  web_settings = merge(
    {
      APPLICATIONINSIGHTS_CONNECTION_STRING = module.monitor.connection_string
      AUTH_URL                              = local.web_public_url
      AUTH_TRUST_HOST                       = "true"
      ENTRA_TENANT_ID                       = var.entra_tenant_id
      ENTRA_CLIENT_ID                       = var.entra_web_client_id
      ENTRA_API_SCOPE                       = var.entra_api_scope
      HOSTNAME                              = "0.0.0.0"
    },
    var.entra_subdomain != null ? {
      ENTRA_SUBDOMAIN = var.entra_subdomain
    } : {},
    var.enable_secret_references ? {
      AUTH_SECRET         = local.kv_ref["AUTH_SECRET"]
      ENTRA_CLIENT_SECRET = local.kv_ref["ENTRA_CLIENT_SECRET"]
    } : {},
  )

  # The browser-test web app: no Entra, the test sign-in key instead (the web app refuses both together).
  e2e_web_settings = merge(
    {
      APPLICATIONINSIGHTS_CONNECTION_STRING = module.monitor.connection_string
      AUTH_URL                              = local.e2e_web_default_url
      AUTH_TRUST_HOST                       = "true"
      ENTRA_TENANT_ID                       = ""
      ENTRA_CLIENT_ID                       = ""
      ENTRA_CLIENT_SECRET                   = ""
      ENTRA_API_SCOPE                       = ""
      HOSTNAME                              = "0.0.0.0"
    },
    var.enable_secret_references ? {
      AUTH_SECRET     = local.kv_ref["AUTH_SECRET"]
      E2E_SIGNING_KEY = local.kv_ref["E2E_SIGNING_KEY"]
    } : {},
  )

  functions_settings = {
    APPLICATIONINSIGHTS_CONNECTION_STRING = module.monitor.connection_string
    "ConnectionStrings__ColorlyDb"        = module.sql.connection_string
    "servicebus__fullyQualifiedNamespace" = module.service_bus.fully_qualified_namespace
  }

  landing_settings = {
    APPLICATIONINSIGHTS_CONNECTION_STRING = module.monitor.connection_string
    HOSTNAME                              = "0.0.0.0"
  }
}

# ---------------------------------------------------------------- foundations

module "monitor" {
  source              = "../../modules/monitor"
  workspace_name      = local.log_name
  app_insights_name   = local.appi_name
  location            = var.location
  resource_group_name = local.rg
  tags                = local.tags
}

module "key_vault" {
  source              = "../../modules/key-vault"
  name                = local.kv_name
  location            = var.location
  resource_group_name = local.rg
  tags                = local.tags
}

module "sql" {
  source              = "../../modules/sql-database"
  server_name         = local.sql_name
  database_name       = local.sqldb_name
  location            = coalesce(var.sql_location, var.location)
  resource_group_name = local.rg
  admin_login         = var.sql_admin_login
  admin_object_id     = var.sql_admin_object_id
  tags                = local.tags
}

module "service_bus" {
  source              = "../../modules/service-bus"
  name                = local.sbns_name
  location            = var.location
  resource_group_name = local.rg
  tags                = local.tags
}

module "avatar_storage" {
  source              = "../../modules/avatar-storage"
  name                = local.st_media
  location            = var.location
  resource_group_name = local.rg
  tags                = local.tags
}

# ---------------------------------------------------------------- apps (one plan)

module "api" {
  source              = "../../modules/app-service"
  plan_name           = local.plan_name
  api_name            = local.api_name
  location            = var.location
  resource_group_name = local.rg
  sku_name            = var.app_service_sku
  app_settings        = local.api_settings
  tags                = local.tags
}

module "web" {
  source              = "../../modules/web-app"
  name                = local.web_name
  location            = var.location
  resource_group_name = local.rg
  service_plan_id     = module.api.plan_id
  app_settings        = local.web_settings
  tags                = local.tags
}

module "landing" {
  source              = "../../modules/web-app"
  name                = local.landing_name
  location            = var.location
  resource_group_name = local.rg
  service_plan_id     = module.api.plan_id
  app_settings        = local.landing_settings
  tags                = local.tags
}

module "web_e2e" {
  count               = var.enable_e2e_web ? 1 : 0
  source              = "../../modules/web-app"
  name                = local.e2e_web_name
  location            = var.location
  resource_group_name = local.rg
  service_plan_id     = module.api.plan_id
  app_settings        = local.e2e_web_settings
  tags                = local.tags
}

module "functions" {
  source               = "../../modules/functions"
  name                 = local.func_name
  storage_account_name = local.st_func
  location             = var.location
  resource_group_name  = local.rg
  service_plan_id      = module.api.plan_id
  app_settings         = local.functions_settings
  tags                 = local.tags
}

# ---------------------------------------------------------------- access (managed identities, no keys)

locals {
  role_assignments = merge(
    {
      "deployer-kv-officer"       = { scope = module.key_vault.id, role = "Key Vault Secrets Officer", principal = data.azurerm_client_config.current.object_id, type = "User" }
      "api-kv"                    = { scope = module.key_vault.id, role = "Key Vault Secrets User", principal = module.api.api_principal_id, type = "ServicePrincipal" }
      "web-kv"                    = { scope = module.key_vault.id, role = "Key Vault Secrets User", principal = module.web.principal_id, type = "ServicePrincipal" }
      "functions-kv"              = { scope = module.key_vault.id, role = "Key Vault Secrets User", principal = module.functions.principal_id, type = "ServicePrincipal" }
      "api-avatars"               = { scope = module.avatar_storage.id, role = "Storage Blob Data Contributor", principal = module.api.api_principal_id, type = "ServicePrincipal" }
      "functions-avatars"         = { scope = module.avatar_storage.id, role = "Storage Blob Data Contributor", principal = module.functions.principal_id, type = "ServicePrincipal" }
      "api-servicebus-sender"     = { scope = module.service_bus.id, role = "Azure Service Bus Data Sender", principal = module.api.api_principal_id, type = "ServicePrincipal" }
      "api-servicebus-receiver"   = { scope = module.service_bus.id, role = "Azure Service Bus Data Receiver", principal = module.api.api_principal_id, type = "ServicePrincipal" }
      "functions-servicebus"      = { scope = module.service_bus.id, role = "Azure Service Bus Data Receiver", principal = module.functions.principal_id, type = "ServicePrincipal" }
      "api-document-intelligence" = { scope = data.azurerm_cognitive_account.document_intelligence.id, role = "Cognitive Services User", principal = module.api.api_principal_id, type = "ServicePrincipal" }
    },
    var.enable_e2e_web ? {
      "web-e2e-kv" = { scope = module.key_vault.id, role = "Key Vault Secrets User", principal = module.web_e2e[0].principal_id, type = "ServicePrincipal" }
    } : {},
  )
}

resource "azurerm_role_assignment" "this" {
  for_each = local.role_assignments

  scope                = each.value.scope
  role_definition_name = each.value.role
  principal_id         = each.value.principal
  principal_type       = each.value.type
}

# ---------------------------------------------------------------- domain (after the domain is bought)

module "dns_zone" {
  count               = var.domain_name == null ? 0 : 1
  source              = "../../modules/dns-zone"
  domain_name         = var.domain_name
  resource_group_name = local.rg
  tags                = local.tags
}

module "custom_domain_web" {
  count                        = var.domain_name != null && var.enable_custom_domains ? 1 : 0
  source                       = "../../modules/custom-domain"
  hostname_label               = var.web_hostname_label
  dns_zone_name                = module.dns_zone[0].name
  dns_zone_resource_group_name = local.rg
  app_name                     = module.web.name
  app_resource_group_name      = local.rg
  app_default_hostname         = module.web.default_hostname
  verification_id              = module.web.custom_domain_verification_id
  tags                         = local.tags
}

module "custom_domain_api" {
  count                        = var.domain_name != null && var.enable_custom_domains ? 1 : 0
  source                       = "../../modules/custom-domain"
  hostname_label               = var.api_hostname_label
  dns_zone_name                = module.dns_zone[0].name
  dns_zone_resource_group_name = local.rg
  app_name                     = module.api.api_name
  app_resource_group_name      = local.rg
  app_default_hostname         = module.api.api_default_hostname
  verification_id              = module.api.api_custom_domain_verification_id
  tags                         = local.tags
}

module "custom_domain_landing" {
  count                        = var.domain_name != null && var.enable_custom_domains ? 1 : 0
  source                       = "../../modules/custom-domain"
  hostname_label               = var.landing_hostname_label
  dns_zone_name                = module.dns_zone[0].name
  dns_zone_resource_group_name = local.rg
  app_name                     = module.landing.name
  app_resource_group_name      = local.rg
  app_default_hostname         = module.landing.default_hostname
  verification_id              = module.landing.custom_domain_verification_id
  tags                         = local.tags
}

# ---------------------------------------------------------------- cost guard

module "budget" {
  count           = length(var.alert_emails) > 0 ? 1 : 0
  source          = "../../modules/budget"
  name            = local.budget_name
  subscription_id = data.azurerm_client_config.current.subscription_id
  amount          = var.budget_amount
  contact_emails  = var.alert_emails
}

# ---------------------------------------------------------------- alerts

module "alerts" {
  count               = length(var.alert_emails) > 0 ? 1 : 0
  source              = "../../modules/alerts"
  name_prefix         = "${local.workload}-${local.environment}-${local.region_code}-${local.instance}"
  resource_group_name = local.rg
  emails              = var.alert_emails
  api_id              = module.api.api_id
  plan_id             = module.api.plan_id
  tags                = local.tags
}
