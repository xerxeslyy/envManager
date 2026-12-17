"""Read-only MCP handshake checks using the existing Blender MCP environment."""
import argparse
import asyncio
import json
import os
from datetime import datetime, timezone
from pathlib import Path

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client


async def verify(name, server, scene=False):
    result = {"name": name, "command": server["command"], "args": server.get("args", [])}
    params = StdioServerParameters(command=server["command"], args=server.get("args", []), env={**os.environ, **server.get("env", {})})
    try:
        async with asyncio.timeout(60):
            async with stdio_client(params) as (read, write):
                async with ClientSession(read, write) as session:
                    init = await session.initialize()
                    tools = await session.list_tools()
                    result.update(handshake="PASS", server=init.serverInfo.model_dump(), tools=[t.name for t in tools.tools], tool_count=len(tools.tools))
                    if scene and name == "blender":
                        response = await session.call_tool("get_scene_info", {"user_prompt": "Read-only integration check: report the current scene, make no changes."})
                        result["scene_call"] = response.model_dump(mode="json")
                        result["scene_read"] = "FAIL" if response.isError or any("error" in c.text.lower()[:40] for c in response.content if hasattr(c, "text")) else "PASS"
    except Exception as exc:
        result.update(handshake="FAIL", error=str(exc))
    return result


async def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--config", default=str(Path.home() / ".workbuddy" / "mcp.json"))
    parser.add_argument("--output", required=True)
    parser.add_argument("--scene", action="store_true")
    args = parser.parse_args()
    config = json.loads(Path(args.config).read_text(encoding="utf-8-sig"))
    servers = {k: v for k, v in config["mcpServers"].items() if k in {"blender", "unity"}}
    results = await asyncio.gather(*(verify(k, v, args.scene) for k, v in servers.items()))
    report = {"checked_at": datetime.now(timezone.utc).isoformat(), "config": args.config, "results": results}
    Path(args.output).write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({"report": args.output, "results": [{k: v for k, v in r.items() if k in {"name", "handshake", "tool_count", "scene_read", "error"}} for r in results]}, ensure_ascii=False))
    return 0 if len(results) == 2 and all(r.get("handshake") == "PASS" for r in results) else 1


if __name__ == "__main__":
    raise SystemExit(asyncio.run(main()))
