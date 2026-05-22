import json
import os
import time
import uuid
from pathlib import Path
from typing import Any

from mcp.server.fastmcp import FastMCP

mcp = FastMCP("Space Engineers MCP Bridge")

APPDATA = os.environ.get("APPDATA")
DEFAULT_STORAGE = (
    Path(APPDATA) / "SpaceEngineers" / "Storage"
    if APPDATA
    else Path.home() / "AppData" / "Roaming" / "SpaceEngineers" / "Storage"
)

STORAGE = Path(os.environ.get("SE_MCP_STORAGE", str(DEFAULT_STORAGE)))

COMMAND_FILE = STORAGE / "se_mcp_command.txt"
RESULT_FILE = STORAGE / "se_mcp_result.json"
TELEMETRY_FILE = STORAGE / "se_mcp_telemetry.json"


def read_json(path: Path) -> dict[str, Any]:
    if not path.exists():
        return {"ok": False, "message": f"Missing file: {path}"}

    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except Exception as e:
        return {"ok": False, "message": f"Failed reading {path}: {e}"}


def send_command(verb: str, arg: str = "", timeout: float = 8.0) -> dict[str, Any]:
    STORAGE.mkdir(parents=True, exist_ok=True)

    command_id = str(uuid.uuid4())

    body = f"id={command_id}\nverb={verb}\narg={arg}\n"

    tmp = COMMAND_FILE.with_suffix(".tmp")
    tmp.write_text(body, encoding="utf-8")
    os.replace(tmp, COMMAND_FILE)

    start = time.time()

    while time.time() - start < timeout:
        result = read_json(RESULT_FILE)

        if result.get("id") == command_id:
            return result

        time.sleep(0.25)

    return {
        "ok": False,
        "id": command_id,
        "message": "Timed out waiting for Space Engineers mod. Is the world loaded and the mod active?",
    }


@mcp.tool()
def se_status() -> str:
    """Read current Space Engineers MCP telemetry for grids containing [AI] blocks."""
    return json.dumps(read_json(TELEMETRY_FILE), indent=2)


@mcp.tool()
def se_ping() -> str:
    """Ping the Space Engineers world bridge."""
    return json.dumps(send_command("ping"), indent=2)


@mcp.tool()
def se_show_message(message: str) -> str:
    """Show a chat message in the loaded Space Engineers world."""
    return json.dumps(send_command("show", message), indent=2)


@mcp.tool()
def se_stop_ai_grids() -> str:
    """Emergency stop tagged [AI] grids by disabling gyro override, clearing thrust override, and enabling dampeners."""
    return json.dumps(send_command("stop_ai_grids"), indent=2)


@mcp.tool()
def se_bridge_files() -> str:
    """Show the local bridge file paths used by the Space Engineers MCP bridge."""
    return json.dumps(
        {
            "storage": str(STORAGE),
            "command_file": str(COMMAND_FILE),
            "result_file": str(RESULT_FILE),
            "telemetry_file": str(TELEMETRY_FILE),
        },
        indent=2,
    )


if __name__ == "__main__":
    mcp.run()
