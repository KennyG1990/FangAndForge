#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
VS_DIR="${VS_INSTALL_DIR:-${HOME}/.cache/vintagestory-1.22.8}"
WORK_DIR="${FF_MP_WORK_DIR:-/tmp/ff-mp-run}"
PORT="${FF_MP_PORT:-47820}"
EXTRA_MODS_DIR="${1:-}"
MODE="${2:-standalone}"

if [[ ! -x "$VS_DIR/VintagestoryServer" ]]; then
  echo "ERROR: VintagestoryServer not found at $VS_DIR/VintagestoryServer" >&2
  exit 1
fi

CLIENT_BIN="$REPO_ROOT/tests/headless-mp/ClientRunner/bin/Release/net10.0/FangForgeMpClient"
if [[ ! -x "$CLIENT_BIN" || "${FF_MP_USE_ZIP:-0}" == "1" || "${FF_MP_REBUILD:-0}" == "1" ]]; then
  echo "Building FangAndForge + ProbeMod + FangForgeMpClient..."
  dotnet build "$REPO_ROOT/FangAndForgeMod.csproj" -c Release -p:VsInstallDir="$VS_DIR"
  dotnet build "$REPO_ROOT/tests/headless-mp/ProbeMod/FangForgeProbe.csproj" -c Release -p:VsInstallDir="$VS_DIR"
  dotnet build "$REPO_ROOT/tests/headless-mp/ClientRunner/FangForgeMpClient.csproj" -c Release -p:VsInstallDir="$VS_DIR"
fi

SRV_DATA="$WORK_DIR/server-data-$MODE"
MOD_STAGE="$WORK_DIR/mods-$MODE"
STATE_FILE="$WORK_DIR/state-$MODE.json"
rm -rf "$SRV_DATA" "$MOD_STAGE" "$STATE_FILE"
mkdir -p "$SRV_DATA/ModConfig/fangforge/packs" "$MOD_STAGE/fangforgeprobe"

# Stage Fang & Forge cleanly — either as a stock release ZIP (FF_MP_USE_ZIP=1) or unpacked folder
if [[ "${FF_MP_USE_ZIP:-0}" == "1" ]]; then
  ZIP_PATH="$MOD_STAGE/FangAndForge.zip"
  python3 - "$REPO_ROOT" "$ZIP_PATH" << 'PY'
import pathlib, sys, zipfile
root = pathlib.Path(sys.argv[1])
out_zip = pathlib.Path(sys.argv[2])
with zipfile.ZipFile(out_zip, "w", compression=zipfile.ZIP_DEFLATED) as zf:
    zf.write(root / "modinfo.json", "modinfo.json")
    zf.write(root / "bin/Release/FangAndForge.dll", "FangAndForge.dll")
    for p in sorted((root / "assets").rglob("*")):
        if p.is_file():
            zf.write(p, p.relative_to(root).as_posix())
# Verify zero test/dev leakage in stock ZIP
with zipfile.ZipFile(out_zip, "r") as zf:
    names = zf.namelist()
    bad = [n for n in names if n.startswith("tests/") or n.endswith(".pdb") or n.endswith(".csproj") or "Probe" in n]
    assert not bad, f"Unexpected dev files in stock ZIP: {bad}"
    print(f"[suite] Packaged clean stock ZIP ({len(names)} files, {out_zip.stat().st_size // 1024} KB)")
PY
else
  mkdir -p "$MOD_STAGE/fangforge"
  cp "$REPO_ROOT/modinfo.json" "$MOD_STAGE/fangforge/"
  cp "$REPO_ROOT/bin/Release/FangAndForge.dll" "$MOD_STAGE/fangforge/"
  cp "$REPO_ROOT/bin/Release/FangAndForge.pdb" "$MOD_STAGE/fangforge/"
  ln -s "$REPO_ROOT/assets" "$MOD_STAGE/fangforge/assets"
fi

# Stage test-only ProbeMod
cp "$REPO_ROOT/tests/headless-mp/ProbeMod/modinfo.json" "$MOD_STAGE/fangforgeprobe/"
cp "$REPO_ROOT/tests/headless-mp/ProbeMod/bin/Release/FangForgeProbe.dll" "$MOD_STAGE/fangforgeprobe/"

# Stage any optional extra mods (e.g. Kin & Craft + Aetherkin for co-enabled runs)
if [[ -n "$EXTRA_MODS_DIR" && -d "$EXTRA_MODS_DIR" ]]; then
  cp -a "$EXTRA_MODS_DIR/." "$MOD_STAGE/"
fi

# Seed a Layer-2 ModConfig compat pack to verify server->client TCP pack sync (T01)
cat << 'JSON' > "$SRV_DATA/ModConfig/fangforge/packs/test_custom.json"
{
  "packId": "test:modconfig-sync-proof",
  "priority": 160,
  "requiredMods": [],
  "dropProfiles": [],
  "armorSets": [],
  "weaponLines": [],
  "jewels": []
}
JSON

# Generate & configure superflat offline local test server
"$VS_DIR/VintagestoryServer" --dataPath "$SRV_DATA" --genconfig >/dev/null 2>&1 || true
python3 - "$SRV_DATA/serverconfig.json" "$PORT" "$SRV_DATA/Saves/mp_test.vcdbs" << 'PY'
import json, pathlib, sys
p = pathlib.Path(sys.argv[1])
port = int(sys.argv[2])
save_path = sys.argv[3]
cfg = json.loads(p.read_text(encoding="utf-8-sig")) if p.exists() else {}
cfg["Port"] = port
cfg["Ip"] = "127.0.0.1"
cfg["VerifyPlayerAuth"] = False
cfg["WhitelistMode"] = 0
cfg["AdvertiseServer"] = False
cfg["Upnp"] = False
cfg["AllowPvP"] = True
cfg["DefaultRoleCode"] = "admin"
cfg["MaxClients"] = 8
cfg["WorldConfig"] = {
    "Seed": "424242",
    "SaveFileLocation": save_path,
    "WorldName": "FangForgeMpSuite",
    "AllowCreativeMode": True,
    "PlayStyle": "surviveandbuild",
    "PlayStyleLangCode": "surviveandbuild",
    "WorldType": "superflat",
    "MapSizeY": 256,
    "WorldConfiguration": {
        "worldWidth": "1024000",
        "worldLength": "1024000"
    }
}
p.write_text(json.dumps(cfg, indent=2), encoding="utf-8")
PY

if [[ "$MODE" == "resting" ]]; then
  cat << 'JSON' > "$SRV_DATA/ModConfig/villagers.json"
{
  "Villages": 0,
  "Mods": {
    "fangforge": false
  }
}
JSON
fi

SRV_PID=""
cleanup() {
  if [[ -n "$SRV_PID" ]] && kill -0 "$SRV_PID" 2>/dev/null; then
    kill -TERM "$SRV_PID" 2>/dev/null || true
    wait "$SRV_PID" 2>/dev/null || true
  fi
}
trap cleanup EXIT

start_server() {
  local label="$1"
  local out_log="$WORK_DIR/srv-${MODE}-${label}.out"
  rm -f "$out_log"
  FANGFORGE_MP_TEST=1 "$VS_DIR/VintagestoryServer" \
    --dataPath "$SRV_DATA" \
    --addModPath "$MOD_STAGE" \
    --ip 127.0.0.1 \
    --port "$PORT" > "$out_log" 2>&1 &
  SRV_PID=$!
  for i in $(seq 1 90); do
    if grep -q "Dedicated Server now running" "$out_log" 2>/dev/null; then
      echo "[suite] Server ($label) up in ${i}s"
      return 0
    fi
    if ! kill -0 "$SRV_PID" 2>/dev/null; then
      echo "[suite] ERROR: Server ($label) exited early!" >&2
      tail -n 60 "$out_log" >&2 || true
      exit 1
    fi
    sleep 1
  done
  echo "[suite] ERROR: Server ($label) timed out waiting to start" >&2
  tail -n 60 "$out_log" >&2 || true
  exit 1
}

stop_server_cleanly() {
  if [[ -n "$SRV_PID" ]] && kill -0 "$SRV_PID" 2>/dev/null; then
    echo "[suite] Stopping server cleanly for world save..."
    kill -TERM "$SRV_PID"
    wait "$SRV_PID" || true
    SRV_PID=""
  fi
}

if [[ "$MODE" == "standalone" ]]; then
  start_server "part1"
  "$CLIENT_BIN" --host 127.0.0.1 --port "$PORT" --phase standalone-part1 --state "$STATE_FILE"
  stop_server_cleanly

  echo "[suite] Restarting server to verify Save/Reopen Persistence (T15) + 500-bout Soak (T16)..."
  start_server "part2-reopen"
  "$CLIENT_BIN" --host 127.0.0.1 --port "$PORT" --phase standalone-part2-reopen --state "$STATE_FILE"
  stop_server_cleanly
elif [[ "$MODE" == "coenabled" ]]; then
  start_server "coenabled"
  "$CLIENT_BIN" --host 127.0.0.1 --port "$PORT" --phase coenabled
  stop_server_cleanly
elif [[ "$MODE" == "resting" ]]; then
  start_server "resting"
  "$CLIENT_BIN" --host 127.0.0.1 --port "$PORT" --phase resting
  stop_server_cleanly
fi

echo "[suite] Checking server logs for Fang & Forge or JSON patch errors..."
LOG_FILE="$SRV_DATA/Logs/server-main.log"
if grep -iE "\[Error\]|\[Fatal\]" "$LOG_FILE" | grep -iE "fangforge|tactical-ai|rest\.json|Patch" >/dev/null 2>&1; then
  echo "[suite] ERROR: Found Fang & Forge errors in $LOG_FILE:" >&2
  grep -iE "\[Error\]|\[Fatal\]" "$LOG_FILE" | grep -iE "fangforge|tactical-ai|rest\.json|Patch" >&2
  exit 1
fi
grep -E "fangforge|JsonPatch Loader|Villagers: there can be" "$LOG_FILE" | tail -n 30 || true
echo "[suite] MODE=$MODE ALL CHECKS PASSED!"
