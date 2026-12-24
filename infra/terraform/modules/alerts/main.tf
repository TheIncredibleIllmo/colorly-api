# Basic alerts for an environment: an email action group and seven metric alerts. Metric alerts are cheap
# (the first ten rules a month are free), and a few well-chosen ones beat many noisy ones.

resource "azurerm_monitor_action_group" "this" {
  name                = "ag-${var.name_prefix}"
  resource_group_name = var.resource_group_name
  short_name          = "colorly"
  tags                = var.tags

  dynamic "email_receiver" {
    for_each = var.emails
    content {
      name                    = "email-${email_receiver.key}"
      email_address           = email_receiver.value
      use_common_alert_schema = true
    }
  }
}

resource "azurerm_monitor_metric_alert" "api_errors" {
  name                = "alert-${var.name_prefix}-api-5xx"
  resource_group_name = var.resource_group_name
  scopes              = [var.api_id]
  description         = "The API answered more than 5 server errors (5xx) in 15 minutes."
  severity            = 2
  frequency           = "PT5M"
  window_size         = "PT15M"
  tags                = var.tags

  criteria {
    metric_namespace = "Microsoft.Web/sites"
    metric_name      = "Http5xx"
    aggregation      = "Total"
    operator         = "GreaterThan"
    threshold        = 5
  }

  action {
    action_group_id = azurerm_monitor_action_group.this.id
  }
}

resource "azurerm_monitor_metric_alert" "api_slow" {
  name                = "alert-${var.name_prefix}-api-slow"
  resource_group_name = var.resource_group_name
  scopes              = [var.api_id]
  description         = "The API's average response time was above 2 seconds for 15 minutes."
  severity            = 3
  frequency           = "PT5M"
  window_size         = "PT15M"
  tags                = var.tags

  criteria {
    metric_namespace = "Microsoft.Web/sites"
    metric_name      = "HttpResponseTime"
    aggregation      = "Average"
    operator         = "GreaterThan"
    threshold        = 2
  }

  action {
    action_group_id = azurerm_monitor_action_group.this.id
  }
}

resource "azurerm_monitor_metric_alert" "plan_cpu" {
  name                = "alert-${var.name_prefix}-plan-cpu"
  resource_group_name = var.resource_group_name
  scopes              = [var.plan_id]
  description         = "The shared server plan's CPU was above 85% for 15 minutes."
  severity            = 3
  frequency           = "PT5M"
  window_size         = "PT15M"
  tags                = var.tags

  criteria {
    metric_namespace = "Microsoft.Web/serverfarms"
    metric_name      = "CpuPercentage"
    aggregation      = "Average"
    operator         = "GreaterThan"
    threshold        = 85
  }

  action {
    action_group_id = azurerm_monitor_action_group.this.id
  }
}

resource "azurerm_monitor_metric_alert" "plan_memory" {
  name                = "alert-${var.name_prefix}-plan-memory"
  resource_group_name = var.resource_group_name
  scopes              = [var.plan_id]
  description         = "The shared server plan's memory was above 85% for 15 minutes."
  severity            = 3
  frequency           = "PT5M"
  window_size         = "PT15M"
  tags                = var.tags

  criteria {
    metric_namespace = "Microsoft.Web/serverfarms"
    metric_name      = "MemoryPercentage"
    aggregation      = "Average"
    operator         = "GreaterThan"
    threshold        = 85
  }

  action {
    action_group_id = azurerm_monitor_action_group.this.id
  }
}

# Abuse: someone hammering the API gets 401, 403, 404 or 429 answers.
resource "azurerm_monitor_metric_alert" "api_refused" {
  name                = "alert-${var.name_prefix}-api-4xx"
  resource_group_name = var.resource_group_name
  scopes              = [var.api_id]
  description         = "The API refused more than 300 requests (4xx, which includes the rate limit) in 15 minutes."
  severity            = 2
  frequency           = "PT5M"
  window_size         = "PT15M"
  tags                = var.tags

  criteria {
    metric_namespace = "Microsoft.Web/sites"
    metric_name      = "Http4xx"
    aggregation      = "Total"
    operator         = "GreaterThan"
    threshold        = 300
  }

  action {
    action_group_id = azurerm_monitor_action_group.this.id
  }
}

resource "azurerm_monitor_metric_alert" "database_size" {
  name                = "alert-${var.name_prefix}-sql-size"
  resource_group_name = var.resource_group_name
  scopes              = [var.database_id]
  description         = "The database is more than 25% full. Real use is about 1%, so something is filling it."
  severity            = 2
  frequency           = "PT1H"
  window_size         = "PT1H"
  tags                = var.tags

  criteria {
    metric_namespace = "Microsoft.Sql/servers/databases"
    metric_name      = "storage_percent"
    aggregation      = "Maximum"
    operator         = "GreaterThan"
    threshold        = 25
  }

  action {
    action_group_id = azurerm_monitor_action_group.this.id
  }
}

resource "azurerm_monitor_metric_alert" "database_busy" {
  name                = "alert-${var.name_prefix}-sql-busy"
  resource_group_name = var.resource_group_name
  scopes              = [var.database_id]
  description         = "The database used more than 90% of its capacity (DTU) for 15 minutes."
  severity            = 3
  frequency           = "PT5M"
  window_size         = "PT15M"
  tags                = var.tags

  criteria {
    metric_namespace = "Microsoft.Sql/servers/databases"
    metric_name      = "dtu_consumption_percent"
    aggregation      = "Average"
    operator         = "GreaterThan"
    threshold        = 90
  }

  action {
    action_group_id = azurerm_monitor_action_group.this.id
  }
}
