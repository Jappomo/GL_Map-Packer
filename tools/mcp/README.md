# GL Map Packer MCP server

`glmap-mcp.js` is a tiny, dependency-free [MCP](https://modelcontextprotocol.io) server that exposes GL Map Packer's operations as tools, so an AI agent (Claude Code, Claude Desktop, Cursor, ...) can call them directly instead of manipulating images itself.

It just forwards each tool call to the app's command line (see [`docs/CLI.md`](../../docs/CLI.md)) and returns the JSON result. It needs **Node.js** and the app's `GLMapPacker.exe`.

## Setup

Add this to your agent's MCP config (in the app: **Settings → Automation → Copy MCP config** fills in the paths for you):

```json
{
  "mcpServers": {
    "glmap": {
      "command": "node",
      "args": ["C:\\path\\to\\mcp\\glmap-mcp.js"],
      "env": { "GLMAP_EXE": "C:\\path\\to\\GLMapPacker.exe" }
    }
  }
}
```

If `GLMAP_EXE` is not set, the server looks for `GLMapPacker.exe` one folder up from the script.

## Tools

`convert`, `merge`, `validate`, `pack`, `unpack`, `resize`, `upscale`, `adjust`, `atlas`. Each takes the same options as the matching CLI command and returns `{ ok, output(s), ... }`.
