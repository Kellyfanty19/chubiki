#!/usr/bin/env python3
"""
Chubiki Unity MCP Server (Stdio JSON-RPC 2.0, zero external dependencies).
Connects Antigravity to Unity 6.7 Editor via UnityProject/Assets/Editor/UnityMcpBridge.cs (127.0.0.1:27182).
"""

import json
import os
import sys
import urllib.error
import urllib.request

BRIDGE_URL = os.environ.get("UNITY_MCP_BRIDGE_URL", "http://127.0.0.1:27182/")
SERVER_NAME = "chubiki-unity-mcp"
SERVER_VERSION = "1.0.0"

TOOLS = [
    {
        "name": "unity_get_editor_state",
        "description": "Get current Unity Editor state (version, active scene, dirty flag, Play Mode, compiling status).",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "unity_list_scene_objects",
        "description": "List all GameObjects in the active Unity scene with hierarchy paths, active flags, tags, and components.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "unity_get_object_info",
        "description": "Inspect a specific GameObject in the active Unity scene by name or hierarchy path.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "name": {"type": "string", "description": "GameObject name or hierarchy path (e.g. 'Canvas/TopRightPanel' or 'Player')."}
            },
            "required": ["name"],
            "additionalProperties": False,
        },
    },
    {
        "name": "unity_create_gameobject",
        "description": "Create a new GameObject in the active Unity scene (with Undo support).",
        "inputSchema": {
            "type": "object",
            "properties": {
                "name": {"type": "string", "description": "Name of the new GameObject."},
                "parent": {"type": "string", "description": "Optional parent GameObject name or path."},
                "tag": {"type": "string", "description": "Optional Unity tag (e.g. 'Player')."},
                "x": {"type": "number", "description": "Local X position (default 0)."},
                "y": {"type": "number", "description": "Local Y position (default 0)."},
                "z": {"type": "number", "description": "Local Z position (default 0)."},
            },
            "required": ["name"],
            "additionalProperties": False,
        },
    },
    {
        "name": "unity_add_component",
        "description": "Attach a Unity or C# Component (e.g. 'StoryController', 'BoxCollider2D', 'Rigidbody2D') to a GameObject.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "objectName": {"type": "string", "description": "Target GameObject name or path."},
                "componentType": {"type": "string", "description": "Component short or full type name."},
            },
            "required": ["objectName", "componentType"],
            "additionalProperties": False,
        },
    },
    {
        "name": "unity_set_active",
        "description": "Enable or disable a GameObject in the active Unity scene.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "name": {"type": "string", "description": "GameObject name or path."},
                "active": {"type": "boolean", "description": "True to activate, false to deactivate."},
            },
            "required": ["name", "active"],
            "additionalProperties": False,
        },
    },
    {
        "name": "unity_save_scene",
        "description": "Save all open Unity scenes and project assets.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "unity_refresh_assets",
        "description": "Trigger Unity AssetDatabase.Refresh() to reimport modified scripts or assets.",
        "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    },
    {
        "name": "unity_toggle_play_mode",
        "description": "Enter, exit, or toggle Unity Editor Play Mode.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "play": {"type": "boolean", "description": "Optional explicit target state (true = Play, false = Stop)."}
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "unity_get_console_logs",
        "description": "Read recent Unity Editor Console logs, warnings, and errors.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "limit": {"type": "integer", "description": "Max number of recent log entries (1..100, default 30)."}
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "unity_capture_screenshot",
        "description": "Capture a screenshot from Unity Camera ('camera' mode, synchronous) or Game View including Overlay Canvas UI ('game' mode, best in Play Mode).",
        "inputSchema": {
            "type": "object",
            "properties": {
                "path": {"type": "string", "description": "Absolute output PNG file path."},
                "mode": {"type": "string", "description": "'camera' (default, works in Edit/Play) or 'game' (ScreenCapture including UI)."},
                "width": {"type": "integer", "description": "Capture width for 'camera' mode (default 1280)."},
                "height": {"type": "integer", "description": "Capture height for 'camera' mode (default 720)."},
                "cameraX": {"type": "number", "description": "Optional temporary Camera X position for 'camera' mode."},
                "cameraY": {"type": "number", "description": "Optional temporary Camera Y position for 'camera' mode."},
                "orthoSize": {"type": "number", "description": "Optional temporary orthographicSize for 'camera' mode."},
                "superSize": {"type": "integer", "description": "Resolution multiplier (1..2) for 'game' mode (default 1)."},
            },
            "additionalProperties": False,
        },
    },
    {
        "name": "unity_run_menu_item",
        "description": "Execute a Unity Editor menu item (e.g. 'Tools/Chubiki Build/Build Linux x64 (Chubiki)').",
        "inputSchema": {
            "type": "object",
            "properties": {
                "path": {"type": "string", "description": "Exact Unity MenuItem path."},
            },
            "required": ["path"],
            "additionalProperties": False,
        },
    },
]

TOOL_TO_COMMAND = {
    "unity_get_editor_state": "get_editor_state",
    "unity_list_scene_objects": "list_scene_objects",
    "unity_get_object_info": "get_object_info",
    "unity_create_gameobject": "create_gameobject",
    "unity_add_component": "add_component",
    "unity_set_active": "set_active",
    "unity_save_scene": "save_scene",
    "unity_refresh_assets": "refresh_assets",
    "unity_toggle_play_mode": "toggle_play_mode",
    "unity_get_console_logs": "get_console_logs",
    "unity_capture_screenshot": "capture_screenshot",
    "unity_run_menu_item": "run_menu_item",
}


def call_unity_bridge(command: str, args: dict) -> dict:
    payload = json.dumps({"command": command, "args": args or {}}).encode("utf-8")
    req = urllib.request.Request(
        BRIDGE_URL,
        data=payload,
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    try:
        with urllib.request.urlopen(req, timeout=12) as resp:
            return json.loads(resp.read().decode("utf-8"))
    except urllib.error.URLError as exc:
        return {
            "ok": False,
            "error": (
                f"Не удалось подключиться к Unity Editor Bridge ({BRIDGE_URL}): {exc.reason}. "
                "Убедись, что Unity Editor открыт и скрипт Assets/Editor/UnityMcpBridge.cs скомпилирован "
                "(проверить можно в Tools -> Chubiki MCP Bridge -> Status)."
            ),
        }
    except Exception as exc:
        return {"ok": False, "error": f"Ошибка вызова Unity Bridge: {exc}"}


def send_response(obj: dict) -> None:
    sys.stdout.write(json.dumps(obj, ensure_ascii=False) + "\n")
    sys.stdout.flush()


def handle_message(msg: dict) -> None:
    method = msg.get("method")
    msg_id = msg.get("id")
    params = msg.get("params") or {}

    # Notifications have no id and expect no response
    if msg_id is None:
        return

    if method == "initialize":
        protocol_version = params.get("protocolVersion", "2024-11-05")
        send_response(
            {
                "jsonrpc": "2.0",
                "id": msg_id,
                "result": {
                    "protocolVersion": protocol_version,
                    "capabilities": {"tools": {}},
                    "serverInfo": {"name": SERVER_NAME, "version": SERVER_VERSION},
                },
            }
        )
        return

    if method == "ping":
        send_response({"jsonrpc": "2.0", "id": msg_id, "result": {}})
        return

    if method == "tools/list":
        send_response({"jsonrpc": "2.0", "id": msg_id, "result": {"tools": TOOLS}})
        return

    if method == "tools/call":
        tool_name = params.get("name", "")
        arguments = params.get("arguments") or {}
        command = TOOL_TO_COMMAND.get(tool_name)
        if not command:
            send_response(
                {
                    "jsonrpc": "2.0",
                    "id": msg_id,
                    "error": {"code": -32601, "message": f"Unknown tool: {tool_name}"},
                }
            )
            return

        bridge_resp = call_unity_bridge(command, arguments)
        is_error = not bridge_resp.get("ok", False)
        content_text = json.dumps(
            bridge_resp.get("result") if not is_error else {"error": bridge_resp.get("error")},
            ensure_ascii=False,
            indent=2,
        )
        send_response(
            {
                "jsonrpc": "2.0",
                "id": msg_id,
                "result": {
                    "content": [{"type": "text", "text": content_text}],
                    "isError": is_error,
                },
            }
        )
        return

    send_response(
        {
            "jsonrpc": "2.0",
            "id": msg_id,
            "error": {"code": -32601, "message": f"Method not found: {method}"},
        }
    )


def main() -> None:
    for raw_line in sys.stdin:
        line = raw_line.strip()
        if not line:
            continue
        try:
            msg = json.loads(line)
        except json.JSONDecodeError as exc:
            send_response(
                {
                    "jsonrpc": "2.0",
                    "id": None,
                    "error": {"code": -32700, "message": f"Parse error: {exc}"},
                }
            )
            continue
        handle_message(msg)


if __name__ == "__main__":
    main()

