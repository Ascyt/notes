// Makes one script of the modules of CodeMirror, which are only published one by one: the pages load plain scripts (see tsconfig.json). What
// is in it, and what it is called for the scripts, is in the source.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { build } from 'esbuild';

const source = 'Features/Editor/Simple/codemirror.bundle.mjs';
const target = 'Features/Editor/Simple/codemirror.js';

const options = { entryPoints: [source], bundle: true, minify: true, format: 'iife', globalName: 'CodeMirror', target: 'es2022', metafile: true };

// The licenses have to come along with the code: those of every package that something of is in the bundle
const { metafile } = await build({ ...options, write: false });
const used = Object.values(metafile.outputs)[0].inputs;
const packages = [...new Set(Object.keys(used).filter(path => used[path].bytesInOutput > 0)
    .map(path => /^node_modules\/((?:@[^/]+\/)?[^/]+)/.exec(path)?.[1]).filter(Boolean))].sort();
const licenses = packages.map(name => `${name}\n\n${readFileSync(join('node_modules', name, 'LICENSE'), 'utf8').trim()}`);

const { metafile: written } = await build({ ...options, outfile: target, footer: { js: `/*!\n${licenses.join('\n\n----\n\n').replaceAll('*/', '* /')}\n*/` } });
console.log(`Bundled ${packages.length} packages into ${target} (${Math.round(Object.values(written.outputs)[0].bytes / 1024)} KB).`);
