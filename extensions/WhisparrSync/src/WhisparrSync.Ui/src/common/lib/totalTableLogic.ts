/** A table typed `Record<Member, …>` fails the build when a member is added, so its keys are all of them. */
export function membersOf<T extends string>(table: Readonly<Record<T, unknown>>): readonly T[] {
  return Object.keys(table) as T[];
}
