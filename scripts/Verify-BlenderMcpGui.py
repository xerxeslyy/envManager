"""Temporary Blender GUI process for read-only MCP verification; never saves preferences or scenes."""
import os
import sys
from pathlib import Path

import bpy

os.environ["DISABLE_TELEMETRY"] = "true"
addon_dir = Path(os.environ["APPDATA"]) / "Blender Foundation/Blender/5.2/scripts/addons"
sys.path.insert(0, str(addon_dir))
bpy.ops.preferences.addon_enable(module="blender_mcp")
import blender_mcp

stop = Path(__file__).resolve().parent.parent / "reports" / "blender-validation-stop.signal"
stop.unlink(missing_ok=True)
server = blender_mcp.BlenderMCPServer(host="127.0.0.1", port=9876)
server.start()


def finish_when_requested():
    if stop.exists():
        server.stop()
        bpy.ops.wm.quit_blender()
        return None
    return 0.5


bpy.app.timers.register(finish_when_requested, first_interval=0.5)
print("ENVMANAGER_MCP_READY", flush=True)
