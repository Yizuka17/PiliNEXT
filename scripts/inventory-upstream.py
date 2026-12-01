"""Regenerate the migration inventory without copying user data or generated Dart models."""
import argparse
import json
import pathlib
import re
import subprocess

parser = argparse.ArgumentParser()
parser.add_argument("--source", type=pathlib.Path, required=True)
args = parser.parse_args()
root = pathlib.Path(__file__).resolve().parents[1]
routes = re.findall(r"GetPage\(name:\s*'([^']+)'", (args.source / "lib/router/app_pages.dart").read_text(encoding="utf-8"))
keys = re.findall(r"\b\w+\s*=\s*'([^']+)'", (args.source / "lib/utils/storage_key.dart").read_text(encoding="utf-8"))
partial = {"/", "/home", "/hot", "/videoV", "/setting", "/fav", "/favDetail", "/later", "/history", "/search", "/searchResult", "/dynamics", "/follow", "/member", "/loginPage"}
inventory = {
    "source": "https://github.com/Yizuka17/PiliPili",
    "revision": subprocess.check_output(["git", "-C", str(args.source), "rev-parse", "HEAD"], text=True).strip(),
    "target": "native WinUI 3 functional and interaction parity",
    "releaseStatus": "preview; full parity not achieved",
    "routes": [{"route": route, "status": "partial" if route in partial else "not-started"} for route in routes],
    "backup": {"settingsContract": ["setting", "video"], "accountRoleOrder": ["main", "heartbeat", "recommend", "video"], "preserveUnknownFields": True, "keys": sorted(set(keys))},
    "pendingAreas": ["live and live danmaku", "PGC, bangumi, courses", "downloads and offline playback", "private messages and notifications", "rich comments and replies", "dynamic publishing and editing", "full profiles, relations, blacklists", "DLNA and WebDAV", "SponsorBlock, subtitles, AI translation", "all original settings behavior", "full touch gesture parity", "cross-device power measurements"],
}
(root / "docs/migration-inventory.json").write_text(json.dumps(inventory, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(f"Inventory: {len(routes)} routes, {len(set(keys))} storage keys")
