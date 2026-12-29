import { existsSync, readFileSync } from "node:fs";
import { resolve } from "node:path";
import { themes as prismThemes } from "prism-react-renderer";
import type { Config } from "@docusaurus/types";
import type * as Preset from "@docusaurus/preset-classic";
import { readCatalog } from "../scripts/repo-files.mjs";
import type { ExtensionFields } from "./src/types/extensions";

const repoRoot = resolve(__dirname, "..");

// One docs section per catalog entry. The address is the release tag prefix without its slash, and the
// label is the name Cove shows.
const extensions = readCatalog(repoRoot).map((entry) => {
  const id = entry.tagPrefix.replace("/", "");
  const read = (path: string) => JSON.parse(readFileSync(resolve(repoRoot, path), "utf8"));
  const { name } = read(entry.manifestPath) as { name: string };
  // An extension gets its registry file with its first release, or has one with no versions until then.
  const registry = entry.registryManifestPath;
  const released =
    existsSync(resolve(repoRoot, registry)) &&
    (read(registry) as { versions: unknown[] }).versions.length > 0;
  return {
    id,
    label: name,
    released,
    path: `../${entry.path}/docs`,
    route: `/extensions/${id}`,
  };
});

const config: Config = {
  title: "Cove Extensions",
  tagline: "Community extensions for Cove by alextomas955. Not an official Cove project.",
  favicon: "img/favicon.svg",

  future: {
    v4: true,
  },

  // The GitHub Pages project-subpath split.
  url: "https://alextomas955.github.io", // the domain only, never the subpath
  baseUrl: "/cove-extensions/", // the subpath, with a leading and a trailing slash

  organizationName: "alextomas955",
  projectName: "cove-extensions",
  trailingSlash: false, // set explicitly - do not leave undefined

  onBrokenLinks: "throw",

  customFields: {
    extensions: Object.fromEntries(
      extensions.map(({ id, label, released }) => [id, { label, released }]),
    ),
  } satisfies ExtensionFields,

  i18n: {
    defaultLocale: "en",
    locales: ["en"],
  },

  // Parse `.md` as CommonMark and reserve MDX for `.mdx`. The Docusaurus default parses every `.md`
  // as MDX, so an HTML comment or a bare `<Word>` anywhere in a sourced file fails the build. This
  // site sources each extension's own `docs/` folder, including a `CHANGELOG.md` whose primary reader
  // is GitHub, where an HTML comment is the only way to hide a note.
  markdown: {
    format: "detect",
  },

  presets: [
    [
      "classic",
      {
        docs: {
          routeBasePath: "/", // the docs plugin owns the site root
        },
        blog: false,
        theme: {
          customCss: "./src/css/custom.css",
        },
      } satisfies Preset.Options,
    ],
  ],

  // Each extension owns its docs under extensions/<Name>/docs, and one plugin-content-docs instance
  // per extension sources that folder, so there is no site copy to drift from. The preset above keeps
  // the default instance at routeBasePath '/' with no custom id: giving every docs instance a custom
  // id trips docusaurus#211. routeBasePath prefixes stay distinct across instances.
  plugins: [
    ...extensions.map(({ id, path, route }) => [
      "@docusaurus/plugin-content-docs",
      { id, path, routeBasePath: route },
    ]),
    [
      "@docusaurus/plugin-client-redirects",
      {
        // Pages that were renamed or split, so a link someone saved still lands somewhere useful.
        redirects: [{ from: "/extensions/renamer/guide", to: "/extensions/renamer/quick-start" }],
      },
    ],
  ],

  // Offline local search: no Algolia and no network at query time. Registered as a theme, so the
  // classic theme renders its built-in navbar search box.
  themes: [
    [
      "@easyops-cn/docusaurus-search-local",
      {
        hashed: true,
        indexDocs: true,
        // The blog plugin is disabled above, so indexing it would only warn about a missing blog/ dir.
        indexBlog: false,
        docsRouteBasePath: ["/", ...extensions.map(({ route }) => route)],
        docsDir: ["docs", ...extensions.map(({ path }) => path)],
      },
    ],
  ],

  themeConfig: {
    colorMode: {
      respectPrefersColorScheme: true,
    },
    navbar: {
      title: "Cove Extensions",
      logo: { alt: "", src: "img/logo.svg" },
      items: [
        {
          type: "dropdown",
          label: "Extensions",
          position: "left",
          items: extensions.map(({ id, label }) => ({
            type: "docSidebar",
            docsPluginId: id,
            sidebarId: "defaultSidebar",
            label,
          })),
        },
        {
          type: "docSidebar",
          sidebarId: "defaultSidebar",
          label: "Contributing",
          position: "left",
        },
        {
          href: "https://github.com/alextomas955/cove-extensions",
          label: "GitHub",
          position: "right",
        },
      ],
    },
    footer: {
      style: "dark",
      links: [
        {
          title: "Extensions",
          items: [
            { label: "All extensions", to: "/#extensions" },
            ...extensions.map(({ label, route }) => ({ label, to: route })),
          ],
        },
        {
          title: "Project",
          items: [
            { label: "Contributing", to: "/contributing" },
            {
              label: "Security",
              href: "https://github.com/alextomas955/cove-extensions/blob/main/SECURITY.md",
            },
            {
              label: "Code of Conduct",
              href: "https://github.com/alextomas955/cove-extensions/blob/main/CODE_OF_CONDUCT.md",
            },
          ],
        },
        {
          title: "Cove",
          items: [
            { label: "Cove documentation", href: "https://yourcove.net/docs/" },
            { label: "Cove on GitHub", href: "https://github.com/yourcove/cove" },
          ],
        },
      ],
      copyright: `Community extensions by alextomas955, not affiliated with or endorsed by the Cove project. Copyright © ${new Date().getFullYear()} alextomas955.`,
    },
    prism: {
      theme: prismThemes.github,
      darkTheme: prismThemes.dracula,
    },
  } satisfies Preset.ThemeConfig,
};

export default config;
