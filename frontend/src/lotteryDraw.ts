const encoder = new TextEncoder();

const toHex = (bytes: ArrayBuffer) =>
  Array.from(new Uint8Array(bytes), (byte) => byte.toString(16).padStart(2, "0")).join("");

/** Recomputes a draw in the browser. Must match LotteryDraw.cs. */
export async function recomputeDraw(seed: string, lotteryId: string, ticketCount: number, places: number) {
  const bytes = Uint8Array.from(seed.match(/../g) ?? [], (pair) => parseInt(pair, 16));
  const seedHash = toHex(await crypto.subtle.digest("SHA-256", bytes));
  const key = await crypto.subtle.importKey("raw", bytes, { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  const remaining = Array.from({ length: ticketCount }, (_, index) => index + 1);
  const winners: number[] = [];
  for (let place = 0; place < places; place++) {
    const limit = 2 ** 32 - (2 ** 32 % remaining.length);
    let value: number;
    let counter = 0;
    do {
      const digest = await crypto.subtle.sign("HMAC", key, encoder.encode(`${lotteryId}:${place}:${counter++}`));
      value = new DataView(digest).getUint32(0);
    } while (value >= limit);
    winners.push(...remaining.splice(value % remaining.length, 1));
  }
  return { seedHash, winners };
}
