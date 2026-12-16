// Government of Tamil Nadu district directory: https://tndistricts.nic.in/
export const districts = [
  'Ariyalur', 'Chengalpattu', 'Chennai', 'Coimbatore', 'Cuddalore', 'Dharmapuri',
  'Dindigul', 'Erode', 'Kallakurichi', 'Kancheepuram', 'Kanniyakumari', 'Karur',
  'Krishnagiri', 'Madurai', 'Mayiladuthurai', 'Nagapattinam', 'Namakkal', 'Nilgiris',
  'Perambalur', 'Pudukkottai', 'Ramanathapuram', 'Ranipet', 'Salem', 'Sivaganga',
  'Tenkasi', 'Thanjavur', 'Theni', 'Thoothukudi', 'Tiruchirappalli', 'Tirunelveli',
  'Tirupathur', 'Tiruppur', 'Tiruvallur', 'Tiruvannamalai', 'Tiruvarur', 'Vellore',
  'Viluppuram', 'Virudhunagar',
] as const;

const aliases = new Map<string, typeof districts[number]>([
  ['bhavani', 'Erode'], ['tirupur', 'Tiruppur'], ['kanchipuram', 'Kancheepuram'],
  ['kanyakumari', 'Kanniyakumari'], ['the nilgiris', 'Nilgiris'], ['trichy', 'Tiruchirappalli'],
  ['tuticorin', 'Thoothukudi'], ['villupuram', 'Viluppuram'], ['thiruvallur', 'Tiruvallur'],
  ['thiruvarur', 'Tiruvarur'], ['thiruvannamalai', 'Tiruvannamalai'], ['tirupattur', 'Tirupathur'],
]);

export function districtName(raw: string) {
  const key = raw.trim().toLowerCase().replace(/\s+district$/, '');
  return aliases.get(key) ?? districts.find(name => name.toLowerCase() === key) ?? raw.trim();
}

export function searchDistricts(query: string) {
  const term = query.trim().toLowerCase();
  const matches = new Set([...aliases].filter(([alias]) => alias.includes(term)).map(([, name]) => name));
  const results = districts.filter(name => name.toLowerCase().includes(term) || matches.has(name));
  return 'all districts'.includes(term) ? ['All', ...results] : results;
}
