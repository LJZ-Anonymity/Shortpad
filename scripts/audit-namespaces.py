"""Read-only audit of XAML code-behind and CLR namespace references."""
from pathlib import Path
import re
import sys

root = Path(__file__).resolve().parents[1]
excluded = {"bin", "obj", ".git", ".vs"}
sources = [p for p in root.rglob("*.cs") if not excluded.intersection(p.relative_to(root).parts)]
xamls = [p for p in root.rglob("*.xaml") if not excluded.intersection(p.relative_to(root).parts)]
namespace = re.compile(r"\bnamespace\s+([\w.]+)")
classes = re.compile(r"\b(?:class|struct|record|enum|interface)\s+(\w+)")
known_namespaces = set()
for p in sources:
    known_namespaces.update(namespace.findall(p.read_text(encoding="utf-8-sig")))

issues = []
for p in xamls:
    text = p.read_text(encoding="utf-8-sig")
    match = re.search(r'\bx:Class="([^"]+)"', text)
    if match:
        code = Path(str(p) + ".cs")
        if not code.exists():
            issues.append(f"{p.relative_to(root)}: missing code-behind for {match[1]}")
        else:
            cs = code.read_text(encoding="utf-8-sig")
            ns = namespace.search(cs)
            name = match[1].rsplit(".", 1)[-1]
            if not ns or f"{ns[1]}.{name}" != match[1] or name not in classes.findall(cs):
                issues.append(f"{p.relative_to(root)}: x:Class mismatch {match[1]}")
    for ns, assembly in re.findall(r'clr-namespace:([\w.]+)(?:;assembly=([\w.]+))?', text):
        if assembly and not assembly.startswith("Shortpad"):
            continue
        if ns not in known_namespaces:
            issues.append(f"{p.relative_to(root)}: namespace not found in source: {ns}")

print(f"C# {len(sources)}, XAML {len(xamls)}, findings {len(issues)}")
print("\n".join(issues))
sys.exit(bool(issues))
