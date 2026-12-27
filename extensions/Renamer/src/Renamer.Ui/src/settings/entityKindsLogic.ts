import { RENAMABLE_KINDS, type Destination, type KindOptions, type RenamableKind } from "./options";

/**
 * An entry can be null: the server stores `{"Kinds":{"Text":null}}` and returns it. The wire
 * document drops null on a dictionary value, so the generated type does too.
 */
export type KindMap = Partial<Record<RenamableKind, KindOptions | null>>;

/**
 * An absent key and a null value both mean that the kind has no settings of its own, as they do on
 * the server.
 */
export function kindSettings(map: KindMap, kind: RenamableKind): KindOptions {
  return map[kind] ?? { enabled: true, destination: null };
}

/**
 * A kind at its defaults is left out, so that turning a setting on and off again leaves the
 * document as it was.
 *
 * The keys come from the map and not from {@link RENAMABLE_KINDS}, so that an edit does not delete
 * a kind this page does not show.
 */
export function nextKinds(
  map: KindMap,
  kind: RenamableKind,
  enabled: boolean,
  destination: Destination | null,
): Record<string, KindOptions> {
  const kept: Record<string, KindOptions> = {};
  for (const [key, settings] of Object.entries(map)) {
    if (key !== kind && settings != null) kept[key] = settings;
  }
  return enabled && destination === null ? kept : { ...kept, [kind]: { enabled, destination } };
}

export function kindsSummary(map: KindMap): { excluded: number; ownFolder: number } {
  const settings = RENAMABLE_KINDS.map((kind) => kindSettings(map, kind));
  return {
    excluded: settings.filter((s) => !s.enabled).length,
    ownFolder: settings.filter((s) => s.enabled && s.destination !== null).length,
  };
}
