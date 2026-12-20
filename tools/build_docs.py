# Builds the website and the wiki from docs/. Usage: build_docs.py SITE_DIR WIKI_DIR [VERSION]
import html, pathlib, re, shutil, sys
import markdown

ROOT = pathlib.Path(__file__).resolve().parent.parent
PAGES = ['Getting-started', 'Install-firmware', 'Using-with-agents', 'Commands', 'Troubleshooting', 'How-it-works', 'What-works']
URL = 'https://nathanneurotic.github.io/cAIntroller/'
RAW = 'https://raw.githubusercontent.com/NathanNeurotic/cAIntroller/main/docs/'
LINK = re.compile(r'\]\(([A-Za-z-]+)\.md(#[a-z0-9-]+)?\)')
site, wiki = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
version = sys.argv[3] if len(sys.argv) > 3 else 'local build'
site.mkdir(parents=True, exist_ok=True); wiki.mkdir(parents=True, exist_ok=True)

text = {p: (ROOT / 'docs' / (p + '.md')).read_text('utf-8') for p in ['Home'] + PAGES}
extra = {f.stem for f in (ROOT / 'docs').glob('*.md')} - set(text)
if extra: sys.exit('not listed in PAGES: %s' % extra)
title = {p: re.match(r'# (.+)', t).group(1) for p, t in text.items()}
def render(t): return markdown.markdown(t, extensions=['tables', 'fenced_code', 'toc'])
ids = {p: set(re.findall(r'id="([^"]+)"', render(t))) for p, t in text.items()}
for p, t in text.items():
    for to, anchor in LINK.findall(t):
        if to not in text or (anchor and anchor[1:] not in ids[to]): sys.exit('broken link in %s: %s%s' % (p, to, anchor))
    for anchor in re.findall(r'\]\(#([^)]+)\)', t):
        if anchor not in ids[p]: sys.exit('broken link in %s: #%s' % (p, anchor))

INSTALLER = '''<esp-web-install-button manifest="firmware/manifest.json">
<button slot="activate" class="button">Install</button>
<span slot="unsupported">This browser cannot install firmware. Open this page in Chrome or Edge on a PC.</span>
<span slot="not-allowed">Open this page over HTTPS to install.</span>
</esp-web-install-button>
<script type="module" src="https://unpkg.com/esp-web-tools@10.5.2/dist/web/install-button.js?module"></script>'''
template = (ROOT / 'site' / 'page.html').read_text('utf-8')
for p in PAGES:
    t = LINK.sub(lambda m: '](%s.html%s)' % (m[1].lower() if m[1] != 'Home' else 'index', m[2] or ''), text[p])
    body = render(t).replace('<!-- installer -->', INSTALLER)
    body = body.replace('<table>', '<div class="scroll"><table>').replace('</table>', '</table></div>')
    nav = ''.join('<a href="%s.html"%s>%s</a>' % (q.lower(), ' aria-current="page"' if q == p else '', html.escape(title[q])) for q in PAGES)
    out = template.replace('{title}', html.escape(title[p])).replace('{nav}', nav).replace('{body}', body)
    (site / (p.lower() + '.html')).write_text(out, 'utf-8', newline='\n')
(site / 'index.html').write_text((ROOT / 'site' / 'index.html').read_text('utf-8').replace('{version}', html.escape(version)), 'utf-8', newline='\n')
shutil.copy(ROOT / 'site' / 'style.css', site); shutil.copy(ROOT / 'docs' / 'screen.png', site)

for p, t in text.items():
    t = LINK.sub(lambda m: '](%s%s)' % (m[1], m[2] or ''), t).replace('](screen.png)', '](%sscreen.png)' % RAW)
    t = t.replace('<!-- installer -->', '**[Open the installer](%sinstall-firmware.html)**' % URL)
    (wiki / (p + '.md')).write_text(re.sub(r'^# .+\n+', '', t), 'utf-8', newline='\n')
(wiki / '_Sidebar.md').write_text('**[cAIntroller](Home)**\n\n' + ''.join('- [%s](%s)\n' % (title[p], p) for p in PAGES)
    + '\n[Download](https://github.com/NathanNeurotic/cAIntroller/releases/latest)\n', 'utf-8', newline='\n')
(wiki / '_Footer.md').write_text('Made from the [docs folder](https://github.com/NathanNeurotic/cAIntroller/tree/main/docs). Edit it there, because changes made here are replaced.\n', 'utf-8', newline='\n')
print('built %d pages' % len(text))
