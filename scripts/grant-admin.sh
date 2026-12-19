#!/usr/bin/env bash
# Give a user of the dev Entra tenant the Admin app role. They must have signed up first; needs `az login`.
set -euo pipefail
email="${1:?usage: ./scripts/grant-admin.sh <email the user signed up with>}"
cd "$(dirname "$0")/.."

secrets=$(dotnet user-secrets list --project Colorlyb.Api)
setting() {
    local value
    value=$(sed -n "s/^Entra:$1 = //p" <<<"$secrets")
    [ -n "$value" ] || { echo "Entra:$1 is not in user secrets; see README.md." >&2; exit 1; }
    echo "$value"
}
tenant=$(setting TenantId)
client=$(setting ClientId)
subdomain=$(setting Instance | sed -E 's#https://([^.]+)\..*#\1#')

token=$(az account get-access-token --tenant "$tenant" --resource-type ms-graph --query accessToken -o tsv)
graph() { az rest --skip-authorization-header --headers "Authorization=Bearer $token" "Content-Type=application/json" "$@"; }
url=https://graph.microsoft.com/v1.0

user=$(graph --url "$url/users" --uri-parameters \
    "\$filter=identities/any(i:i/issuerAssignedId eq '${email//\'/\'\'}' and i/issuer eq '$subdomain.onmicrosoft.com')" \
    --query "value[0].id" -o tsv)
[ -n "$user" ] || { echo "No user has signed up with $email." >&2; exit 1; }

api=$(graph --url "$url/servicePrincipals" --uri-parameters "\$filter=appId eq '$client'" --query "value[0].id" -o tsv)
role=$(graph --url "$url/servicePrincipals/$api" --query "appRoles[?value=='Admin'].id | [0]" -o tsv)
has=$(graph --url "$url/users/$user/appRoleAssignments" --query "length(value[?appRoleId=='$role' && resourceId=='$api'])" -o tsv)

if [ "$has" = "0" ]; then
    graph --method post --url "$url/servicePrincipals/$api/appRoleAssignedTo" \
        --body "{\"principalId\":\"$user\",\"resourceId\":\"$api\",\"appRoleId\":\"$role\"}" -o none
fi
echo "$email is an Admin. Sign in again to get a token that says so."
