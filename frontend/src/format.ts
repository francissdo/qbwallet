export function dollars(cents: number | bigint): string {
  const amount = BigInt(cents);
  return `$${(amount / 100n).toLocaleString("en-US")}.${String(amount % 100n).padStart(2, "0")}`;
}

export function commissionText(basisPoints: number, flatFee: number, money = false): string {
  const percent = `${basisPoints / 100}%`;
  if (!flatFee) return percent;
  return `${percent} + ${money ? dollars(flatFee) : `${flatFee} credits`}`;
}
