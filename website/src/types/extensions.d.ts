/** What docusaurus.config.ts tells the pages about each extension, by the last part of its address. */
export type ExtensionFields = {
  extensions: Record<string, { label: string; released: boolean }>;
};
