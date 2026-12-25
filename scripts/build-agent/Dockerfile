# The self-hosted Azure Pipelines agent: x64 Ubuntu with what the pipelines expect. See README.md.
FROM ubuntu:24.04
ARG AGENT_VERSION
RUN apt-get update && apt-get install -y --no-install-recommends \
      ca-certificates curl git jq zip unzip sudo python3 openssl procps iproute2 libicu74 docker.io docker-compose-v2 gnupg lsb-release \
 && curl -sL https://aka.ms/InstallAzureCLIDeb | bash \
 && rm -rf /var/lib/apt/lists/*
RUN userdel -r ubuntu && useradd --create-home --uid 1000 --shell /bin/bash agent \
 && echo 'agent ALL=(ALL) NOPASSWD:ALL' > /etc/sudoers.d/agent
RUN mkdir -p /opt/agent \
 && curl -sSfL "https://download.agent.dev.azure.com/agent/${AGENT_VERSION}/vsts-agent-linux-x64-${AGENT_VERSION}.tar.gz" | tar -xz -C /opt/agent \
 && /opt/agent/bin/installdependencies.sh
COPY start.sh /usr/local/bin/start.sh
USER agent
ENTRYPOINT ["bash", "/usr/local/bin/start.sh"]
