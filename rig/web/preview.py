"""Makes one self-contained HTML file from dist/, for looking at the page without the app: preview.py out.html"""
import re, sys
r = lambda f: open(f'dist/{f}', encoding='utf-8').read()
h = re.sub(r'<meta http-equiv.*?>', '', r('index.html'))
h = h.replace('<link rel="stylesheet" href="style.css">', f"<style>{r('style.css')}</style>")
h = h.replace('<script src="app.js"></script>', '<script>' + r('app.js').replace('</script', '<\\/script') + '</script>')
open(sys.argv[1], 'w', encoding='utf-8').write(h)
