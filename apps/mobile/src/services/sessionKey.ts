// Web persistence stays in the existing sessionStorage implementation.
export async function readSession(): Promise<string | null> { return null; }
export async function writeSession(_refresh: string | null) {}
