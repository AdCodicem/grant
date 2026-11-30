import type { SidebarsConfig } from "@docusaurus/plugin-content-docs";

// Diátaxis: one mode per page, each section listed from its folder. The sidebar
// lives in sidebars.json so the release can snapshot it without running
// Docusaurus (.github/scripts/docs-version.mjs).
import sidebarsJson from "./sidebars.json";

const sidebars = sidebarsJson as SidebarsConfig;

export default sidebars;
