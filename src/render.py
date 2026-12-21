from pathlib import Path
from hashlib import sha256
from base64 import b64encode
root=Path(__file__).resolve().parent
js=(root/'panel.js').read_text(encoding='utf8')
html=(root/'layout.html').read_text(encoding='utf8')
html=html.replace('HASH',b64encode(sha256(js.encode()).digest()).decode()).replace('ICON',b64encode((root/'icon.png').read_bytes()).decode()).replace('SCRIPT',js)
(root/'page.html').write_bytes(html.encode())
