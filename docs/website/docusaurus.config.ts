import { themes as prismThemes } from "prism-react-renderer";
import type { Config } from "@docusaurus/types";
import type * as Preset from "@docusaurus/preset-classic";
import { existsSync, readFileSync } from "node:fs";

// Runs in Node.js: no browser APIs here.
const repository = "https://github.com/AdCodicem/grant";

// Released lines (versions.json, written by each stable release): the latest is
// the default documentation, and main is served as the preview under /docs/next.
// Before the first release, main is the only version.
const released: string[] = existsSync("versions.json")
  ? (JSON.parse(readFileSync("versions.json", "utf8")) as string[])
  : [];

const config: Config = {
  title: "Grant",
  tagline: "Production database governance",
  favicon: "img/favicon.ico",

  future: {
    v4: true,
  },

  // GitHub Pages project site: https://adcodicem.github.io/grant/
  url: "https://adcodicem.github.io",
  baseUrl: "/grant/",
  organizationName: "AdCodicem",
  projectName: "grant",
  trailingSlash: false,

  onBrokenLinks: "throw",

  // Generated pages (references) are CommonMark, not MDX: braces and HTML
  // entities would break MDX.
  markdown: {
    format: "detect",
  },

  i18n: {
    defaultLocale: "en",
    locales: ["en"],
  },

  presets: [
    [
      "classic",
      {
        docs: {
          sidebarPath: "./sidebars.ts",
          editUrl: `${repository}/tree/main/docs/website/`,
          ...(released.length === 0
            ? { lastVersion: "current" }
            : {
                versions: {
                  current: {
                    label: "Preview",
                    path: "next",
                    banner: "unreleased",
                  },
                },
              }),
        },
        blog: false,
        theme: {
          customCss: "./src/css/custom.css",
        },
      } satisfies Preset.Options,
    ],
  ],

  themeConfig: {
    colorMode: {
      respectPrefersColorScheme: true,
    },
    navbar: {
      title: "Grant",
      logo: {
        alt: "Grant",
        src: "img/logo.svg",
      },
      items: [
        {
          type: "docSidebar",
          sidebarId: "docs",
          position: "left",
          label: "Documentation",
        },
        { type: "docsVersionDropdown", position: "right" },
        { href: repository, label: "GitHub", position: "right" },
      ],
    },
    footer: {
      style: "dark",
      links: [
        {
          title: "Documentation",
          items: [
            { label: "Tutorials", to: "/docs/tutorials" },
            { label: "How-to guides", to: "/docs/guides" },
            { label: "Reference", to: "/docs/reference" },
            { label: "Concepts", to: "/docs/concepts" },
          ],
        },
        {
          title: "Project",
          items: [
            { label: "GitHub", href: repository },
            {
              label: "Roadmap",
              href: `${repository}/blob/main/docs/roadmap.md`,
            },
            {
              label: "Security policy",
              href: `${repository}/blob/main/SECURITY.md`,
            },
          ],
        },
      ],
      copyright: `Copyright © ${new Date().getFullYear()} AdCodicem. MIT license.`,
    },
    prism: {
      theme: prismThemes.github,
      darkTheme: prismThemes.dracula,
      additionalLanguages: ["csharp", "bash", "json"],
    },
  } satisfies Preset.ThemeConfig,
};

export default config;
