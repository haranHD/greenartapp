const entries = new Map();
exports.WHEN_UNLOCKED_THIS_DEVICE_ONLY = 1;
exports.getItemAsync = async key => entries.get(key) ?? null;
exports.setItemAsync = async (key, value, options) => {
  if (options.keychainAccessible !== 1) throw new Error('Unexpected accessibility');
  entries.set(key, value);
};
exports.deleteItemAsync = async key => { entries.delete(key); };
