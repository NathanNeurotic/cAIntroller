# Builds the website and the wiki from docs/. Usage: build_docs.py SITE_DIR WIKI_DIR [VERSION]
# The website uses the shared documentation theme in site/assets.
import html, json, pathlib, re, shutil, sys
import markdown

ROOT = pathlib.Path(__file__).resolve().parent.parent
GROUPS = [
    ('Start', [('Getting-started', 'start'), ('Downloads', 'releases'), ('Install-firmware', 'cpu'), ('Fixed-BlueRetro', 'install')]),
    ('Using it', [('Using-with-agents', 'controls'), ('Commands', 'terminal'), ('Troubleshooting', 'troubleshoot')]),
    ('Reference', [('How-it-works', 'book'), ('What-works', 'shield'), ('Credits', 'credits')]),
]
PAGES = [p for _, g in GROUPS for p, _ in g]
URL = 'https://nathanneurotic.github.io/cAIntroller/'
RAW = 'https://raw.githubusercontent.com/NathanNeurotic/cAIntroller/main/docs/'
LINK = re.compile(r'\]\(([A-Za-z-]+)\.md(#[a-z0-9-]+)?\)')
site, wiki = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
version = sys.argv[3] if len(sys.argv) > 3 else 'local build'
(site / 'data').mkdir(parents=True, exist_ok=True); wiki.mkdir(parents=True, exist_ok=True)
def write(path, s): path.write_text(s, 'utf-8', newline='\n')

text = {p: (ROOT / 'docs' / (p + '.md')).read_text('utf-8') for p in ['Home'] + PAGES}
extra = {f.stem for f in (ROOT / 'docs').glob('*.md')} - set(text)
if extra: sys.exit('not listed in GROUPS: %s' % extra)
title = {p: re.match(r'# (.+)', t).group(1) for p, t in text.items()}
def render(t): return markdown.markdown(t, extensions=['tables', 'fenced_code', 'toc'])
ids = {p: set(re.findall(r'id="([^"]+)"', render(t))) for p, t in text.items()}
for p, t in text.items():
    for to, anchor in LINK.findall(t):
        if to not in text or (anchor and anchor[1:] not in ids[to]): sys.exit('broken link in %s: %s%s' % (p, to, anchor))
    for anchor in re.findall(r'\]\(#([^)]+)\)', t):
        if anchor not in ids[p]: sys.exit('broken link in %s: #%s' % (p, anchor))

INSTALLER = '''<esp-web-install-button manifest="firmware/manifest.json">
<button slot="activate" class="btn"><span class="icon icon-install"></span>Install</button>
<span slot="unsupported">This browser cannot install firmware. Open this page in Chrome or Edge on a PC.</span>
<span slot="not-allowed">Open this page over HTTPS to install.</span>
</esp-web-install-button>
<script type="module" src="https://unpkg.com/esp-web-tools@10.5.2/dist/web/install-button.js?module"></script>'''
BLUERETRO = INSTALLER.replace('firmware/manifest', 'blueretro/manifest').replace('Install</button>', 'Install BlueRetro</button>')
template = (ROOT / 'site' / 'page.html').read_text('utf-8')
index = []
def plain(h): return ' '.join(html.unescape(re.sub(r'<[^>]+>', ' ', h)).split())
def page(name, heading, body):
    link = '    <a href="%s.html"%s><span class="icon icon-%s"></span>%s</a>\n'
    nav = link % ('index', ' class="active"' if name == 'index' else '', 'home', 'Home')
    for group, items in GROUPS:
        nav += '\n    <h4>%s</h4>\n' % group
        nav += ''.join(link % (q.lower(), ' class="active"' if q.lower() == name else '', i, html.escape(title[q])) for q, i in items)
    first = plain(re.search(r'<p[^>]*>(.*?)</p>', body, re.S)[1]) if name != 'index' else 'Let an AI agent see and control a real PlayStation 2 from a Windows PC, while you play alongside it.'
    full = 'cAIntroller Documentation' if name == 'index' else heading + ' · cAIntroller Docs'
    out = template
    for k, v in (('title', html.escape(full)), ('desc', html.escape(first)), ('nav', nav), ('version', html.escape(version)), ('body', body)):
        out = out.replace('{%s}' % k, v)
    write(site / (name + '.html'), out)
    index.append({'title': heading, 'cat': 'page', 'text': plain(body), 'url': name + '.html'})
    parts = re.split(r'<h2 id="([^"]+)">(.*?)</h2>', body, flags=re.S)
    for a, h, t in zip(parts[1::3], parts[2::3], parts[3::3]):
        index.append({'title': plain(h), 'cat': heading.lower(), 'text': plain(t), 'url': '%s.html#%s' % (name, a)})

page('index', 'cAIntroller Documentation', (ROOT / 'site' / 'home.html').read_text('utf-8'))
for p in PAGES:
    t = LINK.sub(lambda m: '](%s.html%s)' % (m[1].lower() if m[1] != 'Home' else 'index', m[2] or ''), text[p])
    body = render(t).replace('<!-- installer -->', INSTALLER).replace('<!-- blueretro installer -->', BLUERETRO)
    body = re.sub(r'<h1[^>]*>(.*?)</h1>\s*<p>', r'<h1>\1</h1>\n<p class="lead">', body, count=1)
    # A quote that opens with a bold line is a callout.
    body = re.sub(r'<blockquote>\s*<p><strong>(.*?)</strong></p>(.*?)</blockquote>', r'<div class="callout amber"><div class="h">\1</div>\2</div>', body, flags=re.S)
    body = body.replace('<table>', '<div class="table-wrap" style="overflow-x:auto"><table>').replace('</table>', '</table></div>')
    page(p.lower(), title[p], body)
write(site / 'data' / 'search-index.json', json.dumps(index, ensure_ascii=False))
shutil.copytree(ROOT / 'site' / 'assets', site / 'assets', dirs_exist_ok=True)
shutil.copy(ROOT / 'docs' / 'screen.png', site / 'assets')

for p, t in text.items():
    t = LINK.sub(lambda m: '](%s%s)' % (m[1], m[2] or ''), t).replace('](screen.png)', '](%sscreen.png)' % RAW)
    t = t.replace('<!-- installer -->', '**[Open the installer](%sinstall-firmware.html)**' % URL)
    t = t.replace('<!-- blueretro installer -->', '**[Open the installer](%sfixed-blueretro.html)**' % URL)
    write(wiki / (p + '.md'), re.sub(r'^# .+\n+', '', t))
side = '**[cAIntroller](Home)**\n'
for group, items in GROUPS: side += '\n**%s**\n\n' % group + ''.join('- [%s](%s)\n' % (title[p], p) for p, _ in items)
write(wiki / '_Sidebar.md', side + '\n[Website](%s)\n' % URL)
write(wiki / '_Footer.md', (ROOT / 'tools' / 'wiki_footer.md').read_text('utf-8') + '\nMade from the [docs folder](https://github.com/NathanNeurotic/cAIntroller/tree/main/docs). Edit it there, because changes made here are replaced.\n')
print('built %d pages' % (len(PAGES) + 1))
