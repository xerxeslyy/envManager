const fs = require('node:fs');
const path = require('node:path');
const npm = JSON.parse(fs.readFileSync(path.join(path.dirname(process.execPath), 'node_modules/npm/package.json'), 'utf8'));
console.log('Node/npm', process.version, npm.version);
