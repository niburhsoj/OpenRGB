import { build } from 'esbuild';
import { copyFileSync, mkdirSync } from 'fs';

mkdirSync('dist', { recursive: true });
await build({ entryPoints: ['src/main.js'], bundle: true, minify: true, format: 'iife', target: 'es2022', outfile: 'dist/app.js', legalComments: 'eof' });
for (const f of ['index.html', 'style.css']) copyFileSync(`src/${f}`, `dist/${f}`);
