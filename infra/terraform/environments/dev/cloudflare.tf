# Cloudflare's free plan stands in front of the three public names: it hides the apps' addresses, stops floods and serves
# HTTPS to visitors. The Cloudflare side (zone, records, settings) is set with its own CLI, see the README. Here: the apps
# answer only Cloudflare, and show it a Cloudflare origin certificate, because Azure renews its own only when the name
# points straight at the app.
#
# Turn it on only when the domain's nameservers are Cloudflare's; before that it would lock every visitor out.

locals {
  # https://www.cloudflare.com/ips/ (read 2026-12-24). The API has the same list: Colorly.Api/Common/Hosting/CloudflareNetwork.cs.
  cloudflare_ip_ranges = [
    "173.245.48.0/20",
    "103.21.244.0/22",
    "103.22.200.0/22",
    "103.31.4.0/22",
    "141.101.64.0/18",
    "108.162.192.0/18",
    "190.93.240.0/20",
    "188.114.96.0/20",
    "197.234.240.0/22",
    "198.41.128.0/17",
    "162.158.0.0/15",
    "104.16.0.0/13",
    "104.24.0.0/14",
    "172.64.0.0/13",
    "131.0.72.0/22",
    "2400:cb00::/32",
    "2606:4700::/32",
    "2803:f800::/32",
    "2405:b500::/32",
    "2405:8100::/32",
    "2a06:98c0::/29",
    "2c0f:f248::/32",
  ]

  allowed_ip_ranges     = var.behind_cloudflare ? local.cloudflare_ip_ranges : []
  origin_certificate_id = var.behind_cloudflare ? data.azurerm_app_service_certificate.origin[0].id : null
}

# Uploaded by hand, so its private key is in no file and not in the state (README, "Cloudflare").
data "azurerm_app_service_certificate" "origin" {
  count               = var.behind_cloudflare ? 1 : 0
  name                = var.origin_certificate_name
  resource_group_name = local.rg
}
