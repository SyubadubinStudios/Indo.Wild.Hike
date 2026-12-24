import { build, context } from 'esbuild';
import { cp, mkdir } from 'node:fs/promises';

const options = {
  entryPoints: { renderer: 'threejs/main.ts' },
  outdir: 'wwwroot/dist',
  bundle: true,
  format: 'esm',
  target: 'es2022',
  minify: true,
  sourcemap: true,
  logLevel: 'warning',
};

await mkdir('wwwroot/dist/fonts', { recursive: true });
for (const [family, axis] of [['bricolage-grotesque', 'standard'], ['plus-jakarta-sans', 'wght']]) {
  await cp(`node_modules/@fontsource-variable/${family}/files/${family}-latin-${axis}-normal.woff2`, `wwwroot/dist/fonts/${family}.woff2`);
}

if (process.argv.includes('--watch')) {
  const watcher = await context({ ...options, logLevel: 'info' });
  await watcher.watch();
} else {
  await build(options);
}
