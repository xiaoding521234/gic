"""Send one 'execute' request to the Blender MCP bridge (127.0.0.1:9876).

Direct-socket fallback for Codely sessions where the `blender` MCP server
entry is not loaded yet. Talks to the SAME bridge the MCP server uses.

Usage:
    python bridge_client.py <code_file> [timeout_seconds]

The code file's Python code runs inside Blender (main thread) and must set a
`result` variable to a JSON-serializable dict. The bridge response is printed
as JSON: {"status": "ok", "result": {...}} or {"status": "error", ...}.

Run it with the DEPLOYED venv python so the environment matches:
    Windows:      <target>\\.blender-mcp\\.venv\\Scripts\\python.exe bridge_client.py code.py 600
    macOS/Linux:  <target>/.blender-mcp/.venv/bin/python bridge_client.py code.py 600
"""
import json
import socket
import sys

HOST, PORT = "127.0.0.1", 9876


def send_request(code, timeout=60.0):
    with socket.create_connection((HOST, PORT), timeout=timeout) as sock:
        sock.settimeout(timeout)
        req = json.dumps({"type": "execute", "code": code, "strict_json": True})
        sock.sendall(req.encode("utf-8") + b"\0")
        buf = b""
        while b"\0" not in buf:
            chunk = sock.recv(65536)
            if not chunk:
                break
            buf += chunk
    return json.loads(buf.decode("utf-8", "replace").rstrip("\0"))


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("usage: bridge_client.py <code_file> [timeout_seconds]")
        sys.exit(2)
    with open(sys.argv[1], encoding="utf-8") as f:
        code = f.read()
    timeout = float(sys.argv[2]) if len(sys.argv) > 2 else 60.0
    try:
        response = send_request(code, timeout)
    except (socket.timeout, ConnectionRefusedError, OSError) as ex:
        print(json.dumps({"status": "error",
                          "message": "bridge unreachable (is Blender open with the MCP extension?): %s" % ex}))
        sys.exit(1)
    except (json.JSONDecodeError, UnicodeDecodeError):
        # Expected when the executed code stops the bridge server itself
        # (e.g. the uninstaller disabling the add-on): the socket closes
        # before a response can be written.
        print(json.dumps({"status": "error",
                          "message": "bridge closed the connection before responding "
                                     "(expected when the executed code stops the server)"}))
        sys.exit(1)
    print(json.dumps(response, ensure_ascii=False, indent=1))
