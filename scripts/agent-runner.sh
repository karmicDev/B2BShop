#!/usr/bin/env bash
# Runs a fixed set of build/test commands on request from an AI agent.
# The agent writes one line into .agent/request; this script runs the matching
# command, writes the output to .agent/output.log and the exit code to .agent/status.
# Only the commands listed below can run. Stop with Ctrl+C.
set -u
cd "$(dirname "$0")/.."
mkdir -p .agent
echo "agent-runner: waiting for requests in $(pwd)/.agent (Ctrl+C to stop)"
while true; do
  if [[ -f .agent/request ]]; then
    read -r cmd arg < .agent/request
    rm -f .agent/request .agent/status
    case "$cmd" in
      build)   run=(dotnet build B2BShop.slnx) ;;
      test)    if [[ -n "${arg:-}" ]]; then run=(dotnet test B2BShop.Api.Tests --filter "$arg"); else run=(dotnet test B2BShop.Api.Tests); fi ;;
      migration)
        if [[ "${arg:-}" =~ ^[A-Za-z0-9]+$ ]]; then run=(bash -c "cd B2BShop.Api && dotnet tool restore >/dev/null && dotnet ef migrations add $arg"); else echo "invalid migration name" > .agent/output.log; echo 2 > .agent/status; continue; fi ;;
      pending) run=(bash -c "cd B2BShop.Api && dotnet tool restore >/dev/null && dotnet ef migrations has-pending-model-changes") ;;
      *) echo "unknown request: $cmd" > .agent/output.log; echo 2 > .agent/status; continue ;;
    esac
    echo "$(date +%T) running: ${run[*]}"
    "${run[@]}" > .agent/output.log 2>&1
    echo $? > .agent/status
    echo "$(date +%T) done (exit $(cat .agent/status))"
  fi
  sleep 1
done
