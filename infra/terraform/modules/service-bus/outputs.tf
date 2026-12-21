output "id" {
  value = azurerm_servicebus_namespace.this.id
}

output "name" {
  value = azurerm_servicebus_namespace.this.name
}

# The apps reach the namespace by its host name and their managed identity.
output "fully_qualified_namespace" {
  value = "${azurerm_servicebus_namespace.this.name}.servicebus.windows.net"
}
