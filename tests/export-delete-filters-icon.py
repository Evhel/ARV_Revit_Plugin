"""Export the editable SVG and preserve approved action pixels exactly (Python + Pillow, export only)."""
from pathlib import Path
import subprocess
from PIL import Image
root = Path(__file__).resolve().parent.parent
symbols = root / 'assets/icon-standard-20261026'
svg = root / 'src/ARV_Ribbon/Images/DeleteFilters.svg'
subprocess.run(['powershell.exe', '-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', str(root / 'docs/design/export-path-icon.ps1'), '-SvgPath', str(svg), '-ApprovedSymbolDirectory', str(symbols)], check=True)
with Image.open(svg.with_suffix('.png')) as source:
    icon = source.convert('RGBA')
with Image.open(symbols / 'CrossSmall.png') as source:
    cross = source.convert('RGBA')
# The funnel leaves this rectangle empty; replacement avoids rounding premultiplied alpha twice.
icon.paste(cross.crop((20, 20, 30, 30)), (20, 20))
icon.save(svg.with_suffix('.png'))
assert icon.size == (32, 32) and icon.getpixel((31, 31))[3] == 0
for y in range(20, 30):
    for x in range(20, 30):
        assert icon.getpixel((x, y)) == cross.getpixel((x, y))
print('PASS: transparent 32x32 RGBA; approved cross pixels preserved exactly.')
