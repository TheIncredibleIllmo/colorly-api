# Build agent

The pipelines run on a self-hosted agent (pool `Default`, agent `colorly-mac`): Microsoft-hosted minutes run out, and a self-hosted job is free.

| Part | Detail |
|---|---|
| Where | A Colima VM (`ci`) on a Mac, with no Mac folders mounted; 12 GB of memory, a 100 GB system disk and an 80 GB image disk |
| Agent | An x64 Ubuntu container in that VM, using the VM's Docker |
| Create or update | `./scripts/build-agent/setup.sh` |
| Stop / start | `colima stop -p ci` / `colima start -p ci` (the agent starts with it). `~/Library/LaunchAgents/dev.colorly.build-agent.plist` starts it at login |
| Logs | `docker --context colima-ci logs -f build-agent` |

**Keep fork pull requests off.** The repositories are public, and a build runs the code of the pull request. Every pipeline has *Triggers > Pull request validation > Build pull requests from forks* disabled; check it on any new pipeline.

The Mac must be awake for builds to run; a queued build waits until it is.
