const fs = require('node:fs');
const path = require('node:path');
const { createRequire, isBuiltin } = require('node:module');
const project = path.resolve(process.argv[2]);
const manifest = path.join(project, 'package.json');
const pkg = JSON.parse(fs.readFileSync(manifest, 'utf8'));
const requireFromProject = createRequire(manifest);
const dependencies = Object.keys({ ...pkg.dependencies, ...pkg.devDependencies }).filter(name => !name.startsWith('@types/'));
const failures = [];
let checked = 0;
const visited = new Set();
function findManifest(from, name) {
  return (from.resolve.paths(name) || []).map(p => path.join(p, name, 'package.json')).find(p => fs.existsSync(p));
}
function checkTransitive(manifestFile) {
  const actual = fs.realpathSync(manifestFile);
  if (visited.has(actual)) return;
  visited.add(actual);
  const metadata = JSON.parse(fs.readFileSync(actual, 'utf8'));
  const from = createRequire(actual);
  for (const name of Object.keys(metadata.dependencies || {})) {
    if (metadata.optionalDependencies?.[name]) continue;
    if (isBuiltin(name)) continue;
    const found = findManifest(from, name);
    if (!found) throw new Error(`${metadata.name} cannot resolve dependency ${name} from ${actual}`);
    checkTransitive(found);
  }
}
for (const name of dependencies) {
  try {
    // Type-only/configuration packages without runtime entry points are verified by their manifest.
    let resolved;
    try { resolved = requireFromProject.resolve(name); }
    catch {
      const packageFile = findManifest(requireFromProject, name);
      if (!packageFile) throw new Error('package manifest missing');
      const dep = JSON.parse(fs.readFileSync(packageFile, 'utf8'));
      if (dep.name !== name || (!dep.types && !dep.typings && !dep.exports && !dep.main && !dep.bin && !dep.os)) throw new Error('no verifiable entry');
      resolved = packageFile;
    }
    if (!fs.existsSync(resolved)) throw new Error('entry missing');
    checkTransitive(findManifest(requireFromProject, name));
    checked++;
  } catch (error) { failures.push({ name, error: error.message }); }
}
console.log(JSON.stringify({ project, checked, transitivePackages: visited.size, failures, scope: 'direct and transitive dependency-resolution; not a full application test' }, null, 2));
process.exit(failures.length || !checked ? 1 : 0);
