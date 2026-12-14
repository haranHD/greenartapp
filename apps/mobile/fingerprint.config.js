const path = require('node:path');

// EAS mounts this file only on the build worker. Keep it in Android prebuild,
// but omit it from OTA compatibility checks on both the worker and publisher.
// Rebuild Android if the Firebase configuration itself changes.
const googleServicesFile = process.env.GOOGLE_SERVICES_JSON || 'google-services.json';
module.exports = {
  ignorePaths: [path.relative(__dirname, path.resolve(__dirname, googleServicesFile)).split(path.sep).join('/')],
};
