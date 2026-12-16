const fs = require('node:fs');
const path = require('node:path');

module.exports = ({ config }) => {
  const file = process.env.GOOGLE_SERVICES_JSON ||
    (fs.existsSync(path.join(__dirname, 'google-services.json')) && './google-services.json');
  if (file) config.android.googleServicesFile = file;
  const client = process.env.EXPO_PUBLIC_GOOGLE_IOS_CLIENT_ID?.trim();
  if (client) {
    if (!/^[a-zA-Z0-9-]+[.]apps[.]googleusercontent[.]com$/.test(client)) throw new Error("Invalid Google iOS client ID");
    config.plugins.push(["@react-native-google-signin/google-signin", { iosUrlScheme: client.split(".").reverse().join(".") }]);
  }
  return config;
};
