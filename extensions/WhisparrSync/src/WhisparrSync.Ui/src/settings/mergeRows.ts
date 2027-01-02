/**
 * Every row keeps its place when its list is read again, also after it left the list. So no other row
 * moves under a pointer that is on its way to a button.
 */
export function mergeRows<Row>(
  shown: readonly Row[],
  read: readonly Row[],
  keyOf: (row: Row) => string,
): Row[] {
  const byKey = new Map(read.map((row) => [keyOf(row), row]));
  const places = new Set(shown.map(keyOf));
  return [
    ...shown.map((row) => byKey.get(keyOf(row)) ?? row),
    ...read.filter((row) => !places.has(keyOf(row))),
  ];
}
