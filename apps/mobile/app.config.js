const fs = require('node:fs');
const path = require('node:path');

module.exports = ({ config }) => {
  const file = process.env.GOOGLE_SERVICES_JSON ||
    (fs.existsSync(path.join(__dirname, 'google-services.json')) && './google-services.json');
  if (file) config.android.googleServicesFile = file;
  return config;
};
