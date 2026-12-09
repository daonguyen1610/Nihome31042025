import { defineTheme } from "@astryxdesign/core/theme";
import { neutralTheme } from "@astryxdesign/theme-neutral";

const FONT_STACK = '"Be Vietnam Pro", Inter, system-ui, sans-serif';

// Admin look from DESIGN.md. The admin is light only, so both modes get the same value.
const both = (value: string): [string, string] => [value, value];

export const niconAdminTheme = defineTheme({
  name: "nicon-admin",
  extends: neutralTheme,
  tokens: {
    "--color-accent": both("#ca1224"),
    "--color-text-accent": both("#ca1224"),
    "--color-on-accent": both("#ffffff"),
    "--color-accent-muted": both("#f9d2d6"),
    "--color-background-body": both("#f5f6f9"),
    "--color-background-surface": both("#ffffff"),
    "--color-background-card": both("#ffffff"),
    "--color-background-popover": both("#ffffff"),
    "--color-background-muted": both("#f3f4f7"),
    "--color-text-primary": both("#1b1e2d"),
    "--color-text-secondary": both("#5d636f"),
    "--color-border": both("#e2e4e9"),
    "--font-family-body": [FONT_STACK, FONT_STACK],
    "--font-family-heading": [FONT_STACK, FONT_STACK],
    "--radius-element": ["8px", "8px"],
    "--radius-container": ["12px", "12px"],
  },
});
