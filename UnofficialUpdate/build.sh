#!/usr/bin/env bash
set -euo pipefail
clear
cd "$(dirname "$(readlink -f "$0")")"

GAME="/mnt/ntfs-data/SteamLibrary/steamapps/common/Animal Shelter 2"

dotnet build UnofficialUpdate.csproj -c Release -p:GameDir="$GAME" -p:DeployToGame=true
