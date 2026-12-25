#!/usr/bin/env bash
# Creates the build agent on a Mac: a Linux VM that sees none of the Mac's files, and the agent in a container in it.
# Needs: brew install colima; a docker CLI; az login with access to the Azure DevOps organisation.
set -euo pipefail
cd "$(dirname "$0")"
org="${AZP_URL:-https://dev.azure.com/colorly}"
colima start --profile ci --vm-type vz --vz-rosetta --cpu 8 --memory 12 --disk 80 --root-disk 100 --mount none --activate=false
docker=(docker --context colima-ci)
colima ssh -p ci -- sudo sh -c 'mkdir -p /azp/agent /azp/work && chown -R 1000:1000 /azp'
# The integration tests start many app hosts, each watching files: Ubuntu's default of 128 watchers fails them.
colima ssh -p ci -- sudo sh -c 'printf "fs.inotify.max_user_instances=8192\nfs.inotify.max_user_watches=1048576\n" > /etc/sysctl.d/99-build-agent.conf && sysctl -q --system'
gid=$(colima ssh -p ci -- stat -c %g /var/run/docker.sock | tr -d '\r')
version=$(curl -sSf https://api.github.com/repos/microsoft/azure-pipelines-agent/releases/latest | jq -r .tag_name)
"${docker[@]}" build --platform linux/amd64 --build-arg "AGENT_VERSION=${version#v}" -t colorly-build-agent .
"${docker[@]}" rm -f build-agent >/dev/null 2>&1 || true
# A short-lived sign-in token, used once to register; the agent then has its own credential.
AZP_TOKEN=$(az account get-access-token --resource 499b84ac-1321-427f-aa17-267ca6975798 --query accessToken -o tsv)
export AZP_TOKEN
"${docker[@]}" run -d --name build-agent --platform linux/amd64 --restart unless-stopped --network host --ulimit nofile=65536:65536 \
  --group-add "$gid" -v /var/run/docker.sock:/var/run/docker.sock -v /azp:/azp \
  -e AZP_TOKEN -e "AZP_URL=$org" -e AZP_POOL=Default -e AZP_AGENT=colorly-mac >/dev/null \
  colorly-build-agent
