"""Makes ShingekiNoBlock.exe with the compiler every Windows has.   python build.py out.exe [version]"""
import hashlib
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).parent
NET = Path("C:/Windows/Microsoft.NET/Framework64/v4.0.30319")
PARTS = {"Window.xaml": HERE / "Window.xaml", "art.jpg": HERE / "art/art.jpg", "logo.png": HERE / "art/logo.png", "icon.ico": HERE / "art/icon.ico"}
CODE = [HERE / "Core.cs", HERE / "App.cs"]


def source():
    """Changes whenever the launcher does."""
    return hashlib.sha256(b"".join(path.read_bytes() for path in [*PARTS.values(), *CODE])).hexdigest()


def build(out, version=1):
    number = Path(tempfile.mkdtemp()) / "Version.cs"
    number.write_text(f"partial class Core {{ public const int VERSION = {int(version)}; }}")
    run = subprocess.run([str(NET / "csc.exe"), "/nologo", "/target:winexe", "/platform:anycpu", "/optimize+", "/codepage:65001", f"/out:{out}", f"/win32icon:{PARTS['icon.ico']}",
                          "/lib:" + str(NET / "WPF"), *("/r:" + r + ".dll" for r in ("PresentationCore", "PresentationFramework", "WindowsBase", "System.Xaml", "System.Core", "System.Web.Extensions",
                                                                                      "System.IO.Compression", "System.IO.Compression.FileSystem")),
                          *(f"/resource:{path},{name}" for name, path in PARTS.items()), *map(str, CODE), str(number)], capture_output=True, text=True)
    if run.returncode:
        sys.exit(run.stdout + run.stderr)
    return Path(out)


if __name__ == "__main__":
    print(build(*sys.argv[1:]))
