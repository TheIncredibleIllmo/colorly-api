#!/usr/bin/env bash
# One-time setup of Microsoft Graph for the dev tenant: role changes and account deletion (docs/auth/authentication-strategy.md).
#
# Creates (or reuses) the app registration colorly-api-graph-dev, gives it the application permissions
# AppRoleAssignment.ReadWrite.All, User.ReadWrite.All and Application.Read.All (read-only; Graph refuses to list who
# holds the Admin role without it) with admin consent, adds a client secret, and stores
# Graph:TenantId, Graph:ClientId, Graph:ClientSecret, Graph:ApiServicePrincipalId and Graph:AdminAppRoleId in the API's
# user secrets. The secret is never printed and never written anywhere else.
#
# Needs `az login --tenant <dev tenant> --allow-no-subscriptions` as a user who may grant admin consent (Global
# Administrator or Privileged Role Administrator), and Entra:TenantId / Entra:ClientId in user secrets (README.md).
# Running it again keeps the registration and its permissions and adds a new secret (the old one keeps working until
# it expires or is removed in the Entra admin center).
set -euo pipefail
cd "$(dirname "$0")/.."

name=colorly-api-graph-dev
graph_app_id=00000003-0000-0000-c000-000000000000 # Microsoft Graph, the same in every tenant

secrets=$(dotnet user-secrets list --project Colorly.Api)
setting() {
    local value
    value=$(sed -n "s/^Entra:$1 = //p" <<<"$secrets")
    [ -n "$value" ] || { echo "Entra:$1 is not in user secrets; see README.md." >&2; exit 1; }
    echo "$value"
}
tenant=$(setting TenantId)
api_client=$(setting ClientId)

token=$(az account get-access-token --tenant "$tenant" --resource-type ms-graph --query accessToken -o tsv)
graph() { az rest --skip-authorization-header --headers "Authorization=Bearer $token" "Content-Type=application/json" "$@"; }
url=https://graph.microsoft.com/v1.0

# Microsoft Graph's own service principal and the ids of the two application permissions, looked up by name.
graph_sp=$(graph --url "$url/servicePrincipals" --uri-parameters "\$filter=appId eq '$graph_app_id'" --query "value[0].id" -o tsv)
role_id() { graph --url "$url/servicePrincipals/$graph_sp" --query "appRoles[?value=='$1'].id | [0]" -o tsv; }
assignments=$(role_id AppRoleAssignment.ReadWrite.All)
users=$(role_id User.ReadWrite.All)
app_read=$(role_id Application.Read.All)
[ -n "$assignments" ] && [ -n "$users" ] && [ -n "$app_read" ] || { echo "Could not read Microsoft Graph's permissions in this tenant." >&2; exit 1; }

# The app registration and its service principal.
app=$(graph --url "$url/applications" --uri-parameters "\$filter=displayName eq '$name'" --query "value[0]" -o json)
if [ "$app" = "null" ] || [ -z "$app" ]; then
    body=$(printf '{"displayName":"%s","signInAudience":"AzureADMyOrg","requiredResourceAccess":[{"resourceAppId":"%s","resourceAccess":[{"id":"%s","type":"Role"},{"id":"%s","type":"Role"},{"id":"%s","type":"Role"}]}]}' \
        "$name" "$graph_app_id" "$assignments" "$users" "$app_read")
    app=$(graph --method post --url "$url/applications" --body "$body" -o json)
    echo "Created the app registration $name."
fi
app_object=$(jq -r .id <<<"$app")
# A registration made before Application.Read.All was needed: list it among the requested permissions too.
if ! jq -e --arg id "$app_read" '[.requiredResourceAccess[]?.resourceAccess[]?.id] | index($id)' <<<"$app" > /dev/null; then
    access=$(jq -c --arg id "$app_read" --arg graph "$graph_app_id" \
        '{requiredResourceAccess: ((.requiredResourceAccess // []) | map(if .resourceAppId == $graph then .resourceAccess += [{id: $id, type: "Role"}] else . end))}' <<<"$app")
    graph --method patch --url "$url/applications/$app_object" --body "$access" -o none
fi
client=$(jq -r .appId <<<"$app")

sp=$(graph --url "$url/servicePrincipals" --uri-parameters "\$filter=appId eq '$client'" --query "value[0].id" -o tsv)
if [ -z "$sp" ]; then
    sp=$(graph --method post --url "$url/servicePrincipals" --body "{\"appId\":\"$client\"}" --query id -o tsv)
fi

# Admin consent for an application permission is an app role assignment from the app to Microsoft Graph.
for role in "$assignments" "$users" "$app_read"; do
    has=$(graph --url "$url/servicePrincipals/$sp/appRoleAssignments" --query "length(value[?appRoleId=='$role'])" -o tsv)
    if [ "$has" = "0" ]; then
        graph --method post --url "$url/servicePrincipals/$sp/appRoleAssignments" \
            --body "{\"principalId\":\"$sp\",\"resourceId\":\"$graph_sp\",\"appRoleId\":\"$role\"}" -o none
    fi
done
echo "Admin consent is granted for AppRoleAssignment.ReadWrite.All, User.ReadWrite.All and Application.Read.All."

# The API's enterprise application and its Admin role, which role changes assign.
api_sp=$(graph --url "$url/servicePrincipals" --uri-parameters "\$filter=appId eq '$api_client'" --query "value[0].id" -o tsv)
admin_role=$(graph --url "$url/servicePrincipals/$api_sp" --query "appRoles[?value=='Admin'].id | [0]" -o tsv)
[ -n "$api_sp" ] && [ -n "$admin_role" ] || { echo "The API's enterprise application or its Admin role was not found." >&2; exit 1; }

# A new client secret, valid 6 months, straight into user secrets.
end=$(date -u -v+6m +%Y-%m-%dT%H:%M:%SZ 2>/dev/null || date -u -d '+6 months' +%Y-%m-%dT%H:%M:%SZ)
secret=$(graph --method post --url "$url/applications/$app_object/addPassword" \
    --body "{\"passwordCredential\":{\"displayName\":\"local dev $(date -u +%Y-%m-%d)\",\"endDateTime\":\"$end\"}}" --query secretText -o tsv)

project=Colorly.Api
dotnet user-secrets set --project "$project" Graph:TenantId "$tenant" > /dev/null
dotnet user-secrets set --project "$project" Graph:ClientId "$client" > /dev/null
dotnet user-secrets set --project "$project" Graph:ClientSecret "$secret" > /dev/null
dotnet user-secrets set --project "$project" Graph:ApiServicePrincipalId "$api_sp" > /dev/null
dotnet user-secrets set --project "$project" Graph:AdminAppRoleId "$admin_role" > /dev/null
unset secret

echo "Graph settings are in the API's user secrets; the client secret expires $end."
echo "Restart the API, then try GET /api/v1/admin/users (roles appear) and PATCH /api/v1/admin/users/{id}/role."
