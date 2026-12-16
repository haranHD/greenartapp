export function AppleButton(_: { onPress: () => void }) { return null; }
export async function appleToken(): Promise<string | null> {
  throw new Error('Confirm your Apple account on an iOS device.');
}
