const { existsSync, readFileSync } = require('node:fs');
const { resolve } = require('node:path');

const providerSecret = /(?:sk-[a-z0-9_-]{24,}|tvly-[a-z0-9_-]{20,}|re_[a-z0-9_-]{20,}|GOCSPX-[a-z0-9_-]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----)/i;
const serverVariable = /(?:API_?KEY|PASSWORD|SECRET|PRIVATE_?KEY|ACCESS_TOKEN|CONNECTIONSTRINGS|DATABASE_URL)/i;
const mapsVariable = /GOOGLE_MAPS_(?:WEB|(?:IOS_|ANDROID_)?WEBVIEW)_KEY$/;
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

function checkPublicEnv(workspace, prefix, allowed, mode, { ignoredProcessPrefix } = {}) {
  const files = ['.env', '.env.local'];
  if (mode) files.push(`.env.${mode}`, `.env.${mode}.local`);
  const root = resolve(workspace, '../..');
  const fileEntries = [root, workspace].flatMap(directory =>
    files.flatMap(file => readEnvFile(resolve(directory, file))),
  );
  const processEntries = Object.entries(process.env).filter(([name]) =>
    !ignoredProcessPrefix || !name.startsWith(ignoredProcessPrefix),
  );
  const entries = [...fileEntries, ...processEntries];
  const privateValues = entries
    .filter(([name, value]) => !/^(VITE_|EXPO_PUBLIC_)/.test(name) && serverVariable.test(name) && value?.length >= 8)
    .map(([, value]) => value);
  const invalid = new Set();
  const mapsUsingServerCredentials = new Set();
  for (const [name, value] of entries) {
    if (!name.startsWith(prefix) || !value) continue;
    const containsServerCredential = privateValues.some(secret => value.includes(secret));
    if (mapsVariable.test(name) && containsServerCredential) mapsUsingServerCredentials.add(name);
    if (!allowed.includes(name) || providerSecret.test(value) || /\$[{A-Za-z_]/.test(value) ||
        containsServerCredential ||
        (mapsVariable.test(name) && !mapsKey.test(value))) {
      invalid.add(name);
    }
  }

  if (invalid.size) {
    const mapsHint = mapsUsingServerCredentials.size
      ? ` ${[...mapsUsingServerCredentials].sort().join(', ')} must use a separate referrer-restricted Maps JavaScript API key. Leave these settings empty to use OpenStreetMap.`
      : '';
    const legacyMapsName = `${prefix}GOOGLE_MAPS_API_KEY`;
    const legacyMapsHint = invalid.has(legacyMapsName)
      ? ` Remove ${legacyMapsName} from the frontend build environment. For Google Maps, set ${prefix}GOOGLE_MAPS_WEB_KEY to a separate referrer-restricted Maps JavaScript API key.`
      : '';
    throw new Error(`Check public build configuration for ${[...invalid].sort().join(', ')}. Values are not printed.${legacyMapsHint}${mapsHint}`);
  }
}

module.exports = { checkPublicEnv };
