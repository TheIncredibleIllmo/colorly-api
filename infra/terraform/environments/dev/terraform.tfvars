# Values that are safe to commit. Identifiers, emails and anything secret go in secrets.auto.tfvars or TF_VAR_*.
location = "mexicocentral"
# Azure SQL Basic provisioning is restricted in mexicocentral/eastus on this subscription; southcentralus is the nearest available region.
sql_location             = "southcentralus"
app_service_sku          = "B2"
budget_amount            = 40
enable_secret_references = true
domain_name              = "colorly.dev"
enable_custom_domains    = true
entra_subdomain          = "colorlydev"

# Set when the domain is bought and its nameservers point at the Azure zone:
# domain_name = "colorly.dev"

# The nameservers are Cloudflare's: the apps answer only Cloudflare (README, "Cloudflare").
behind_cloudflare = true
