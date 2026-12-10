const { existsSync, readFileSync } = require('node:fs');
const { resolve } = require('node:path');

const providerSecret = /(?:sk-[a-z0-9_-]{24,}|tvly-[a-z0-9_-]{20,}|re_[a-z0-9_-]{20,}|GOCSPX-[a-z0-9_-]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----)/i;
const serverVariable = /(?:API_?KEY|PASSWORD|SECRET|PRIVATE_?KEY|ACCESS_TOKEN|CONNECTIONSTRINGS|DATABASE_URL)/i;
const mapsVariable = /GOOGLE_MAPS_(?:WEB|WEBVIEW)_KEY$/;
const mapsKey = /^AIza[0-9A-Za-z_-]{35}$/;

function readEnvFile(file) {
  if (!existsSync(file)) return [];
  return readFileSync(file, 'utf8').split(/\r?\n/).flatMap(line => {
    const entry = /^\s*(?:export\s+)?([A-Z_][A-Z0-9_]*)\s*=\s*(.*)$/i.exec(line);
    if (!entry) return [];
    const rawValue = entry[2].trim();
    const quotedValue = /^(["'])(.*?)\1(?:\s*#.*)?$/.exec(rawValue);
    const value = quotedValue ? quotedValue[2] : rawValue.split('#', 1)[0].trim();
    return [[entry[1], value]];
  });
}

function checkPublicEnv(workspace, prefix, allowed, mode) {
  const files = ['.env', '.env.local'];
  if (mode) files.push(`.env.${mode}`, `.env.${mode}.local`);
  const root = resolve(workspace, '../..');
  const fileEntries = [root, workspace].flatMap(directory =>
    files.flatMap(file => readEnvFile(resolve(directory, file))),
  );
  const entries = [...fileEntries, ...Object.entries(process.env)];
  const privateValues = entries
    .filter(([name, value]) => !/^(VITE_|EXPO_PUBLIC_)/.test(name) && serverVariable.test(name) && value?.length >= 8)
    .map(([, value]) => value);
  const invalid = new Set();
  for (const [name, value] of entries) {
    if (!name.startsWith(prefix) || !value) continue;
    if (!allowed.includes(name) || providerSecret.test(value) || /\$[{A-Za-z_]/.test(value) ||
        privateValues.some(secret => value.includes(secret)) ||
        (mapsVariable.test(name) && !mapsKey.test(value))) {
      invalid.add(name);
    }
  }

  if (invalid.size) {
    throw new Error(`Check public build configuration for ${[...invalid].sort().join(', ')}. Values are not printed.`);
  }
}

module.exports = { checkPublicEnv };
