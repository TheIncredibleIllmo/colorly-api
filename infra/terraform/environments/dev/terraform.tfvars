# Values that are safe to commit. Identifiers, emails and anything secret go in secrets.auto.tfvars or TF_VAR_*.
location        = "mexicocentral"
app_service_sku = "B1"
budget_amount   = 20

# Set when the domain is bought and its nameservers point at the Azure zone:
# domain_name = "colorly.dev"
