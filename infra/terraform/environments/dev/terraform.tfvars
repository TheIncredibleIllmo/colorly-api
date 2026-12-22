# Values that are safe to commit. Identifiers, emails and anything secret go in secrets.auto.tfvars or TF_VAR_*.
location                 = "mexicocentral"
# Azure SQL Basic provisioning is restricted in mexicocentral/eastus on this subscription; southcentralus is the nearest available region.
sql_location             = "southcentralus"
app_service_sku          = "B1"
budget_amount            = 20
enable_secret_references = true
enable_e2e_web           = true

# Set when the domain is bought and its nameservers point at the Azure zone:
# domain_name = "colorly.dev"
