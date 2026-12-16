export function linkDestination(url: string) {
  switch (url) {
    case 'group.greenart.mobile://home': return 'home';
    case 'group.greenart.mobile://profile': return 'profile';
    case 'group.greenart.mobile://membership': return 'membership';
    default: return null;
  }
}

export function uploadType(name: string, mime?: string | null, document = false) {
  const types: Record<string, string> = {
    jpg: 'image/jpeg', jpeg: 'image/jpeg', png: 'image/png', webp: 'image/webp',
  };
  if (document) types.pdf = 'application/pdf';
  const extension = name.toLowerCase().split('.').pop() ?? '';
  const type = !mime || mime === 'application/octet-stream' ? types[extension] : mime.toLowerCase();
  return Object.values(types).includes(type) ? type : null;
}
