"""Where the Mods scripts find the game, the online servers and the memory cards.

The scripts run against either of two setups:

  Code Designer          PCSX2 with Code Designer's bridge on 127.0.0.1:8765, and the CodeDesigner.Ps2.Multiplayer
                         server with its debug API ($env:Online__DebugApiPort = '10090').
  Code Designer Studio   Ps2Emulator: Studio serves the same bridge on 127.0.0.1:8765, and the emulator's own online
                         servers serve the debug API when Settings > PS2 Online > Debug Api Enabled is on (port 10090).

Both serve the same bridge commands and debug API, so the scripts only need to know where they are:

  SOCOM_BRIDGE      host:port of the bridge (default 127.0.0.1:8765)
  SOCOM_DEBUG_API   URL of the debug API (default: Studio's Debug Api Port setting if set, else http://127.0.0.1:10090)
  SOCOM_CARDS       folder memory cards to look for installed packs in, separated by ';' (':' outside Windows).
                    Default: the folder cards in Studio's emulator settings, and PCSX2's memcards/test.ps2
                    (SOCOM_MEMCARDS moves PCSX2's memcards folder).
"""
import json
import os
import re

DEFAULT_BRIDGE = ("127.0.0.1", 8765)
DEFAULT_DEBUG_API_PORT = 10090


def studio_settings_path():
    """Code Designer Studio's settings.json (it may not exist)."""
    if os.name == "nt":
        base = os.environ.get("APPDATA") or os.path.join(os.path.expanduser("~"), "AppData", "Roaming")
    else:
        base = os.environ.get("XDG_CONFIG_HOME") or os.path.join(os.path.expanduser("~"), ".config")
    return os.path.join(base, "CodeDesignerStudio", "settings.json")


def _jsonc(text):
    """JSON with // and /* */ comments and trailing commas, as VS Code-style settings files allow."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '"':
            j = i + 1
            while j < n and text[j] != '"':
                j += 2 if text[j] == "\\" else 1
            out.append(text[i:j + 1])
            i = j + 1
        elif text.startswith("//", i):
            i = text.find("\n", i) if "\n" in text[i:] else n
        elif text.startswith("/*", i):
            end = text.find("*/", i + 2)
            i = n if end < 0 else end + 2
        else:
            out.append(c)
            i += 1
    return json.loads(re.sub(r",(\s*[}\]])", r"\1", "".join(out)))


def studio_settings():
    """Studio's settings, or {} when Studio is not installed or its file cannot be read."""
    try:
        with open(studio_settings_path(), encoding="utf-8-sig") as f:
            settings = _jsonc(f.read())
        return settings if isinstance(settings, dict) else {}
    except (OSError, ValueError):
        return {}


def bridge_address():
    """(host, port) of the Code Designer bridge."""
    value = os.environ.get("SOCOM_BRIDGE", "").strip()
    if value:
        host, _, port = value.rpartition(":")
        return (host or DEFAULT_BRIDGE[0], int(port))
    return DEFAULT_BRIDGE


def bridge_help():
    host, port = bridge_address()
    return (f"Code Designer bridge not reachable at {host}:{port}. Start the game in Code Designer (PCSX2), or in "
            f"Code Designer Studio (Ps2Emulator, started from Studio so Studio serves the bridge).")


def debug_api_url():
    """The debug API's base URL."""
    value = os.environ.get("SOCOM_DEBUG_API", "").strip()
    if value:
        return value.rstrip("/")
    port = studio_settings().get("ps2Online.debugApiPort")
    if isinstance(port, int) and 0 < port < 65536:
        return f"http://127.0.0.1:{port}"
    return f"http://127.0.0.1:{DEFAULT_DEBUG_API_PORT}"


def debug_api_help(url=None):
    url = url or debug_api_url()
    port = url.rsplit(":", 1)[-1].split("/")[0]
    return (f"Server debug API not reachable at {url}.\n"
            f"  Ps2Emulator (Code Designer Studio): turn on Settings > PS2 Online > Debug Api Enabled (port {port}), "
            f"then start the emulator with Online on.\n"
            f"  Code Designer: start its multiplayer server with $env:Online__DebugApiPort = '{port}' "
            f"(the Debug page's \"Start Code Designer's server\").")


def folder_cards():
    """Folder memory cards that exist, for finding installed packs."""
    value = os.environ.get("SOCOM_CARDS", "").strip()
    if value:
        candidates = [p for p in value.split(os.pathsep) if p.strip()]
    else:
        settings = studio_settings()
        candidates = [settings.get(f"ps2Emulator.memoryCard{slot}") or "" for slot in (1, 2)]
        pcsx2 = os.environ.get("SOCOM_MEMCARDS", os.path.expanduser("~/OneDrive/Documents/PCSX2/memcards"))
        candidates.append(os.path.join(pcsx2, "test.ps2"))
    return [p.strip() for p in candidates if isinstance(p, str) and p.strip() and os.path.isdir(p.strip())]


def main():
    """Prints where the scripts connect and whether each answers."""
    import socket
    import urllib.error
    import urllib.request

    host, port = bridge_address()
    try:
        socket.create_connection((host, port), timeout=3).close()
        print(f"bridge     {host}:{port}  answers")
    except OSError:
        print(f"bridge     {host}:{port}  not reachable\n  {bridge_help()}")
    url = debug_api_url()
    try:
        clients = urllib.request.urlopen(url + "/clients", timeout=5).read().decode()
        print(f"debug API  {url}  answers; lobby clients:\n  " + clients.replace("\n", "\n  "))
    except (urllib.error.URLError, OSError):
        print(f"debug API  {url}  not reachable\n  " + debug_api_help(url).replace("\n", "\n  "))
    cards = folder_cards()
    print("cards      " + ("\n           ".join(cards) if cards else "(no folder memory cards found)"))


if __name__ == "__main__":
    main()
