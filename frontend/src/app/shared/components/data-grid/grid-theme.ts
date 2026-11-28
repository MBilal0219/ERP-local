import { themeQuartz } from 'ag-grid-community';

/**
 * The ONE AG Grid theme (M00 §6). Every value is a CSS variable from styles.css, so light/dark (RealTec)
 * follow the same tokens as the rest of the app with no second palette and no rebuild on theme switch.
 */
export const easGridTheme = themeQuartz.withParams({
  backgroundColor: 'var(--card)',
  foregroundColor: 'var(--foreground)',
  accentColor: 'var(--primary)',
  borderColor: 'var(--border)',
  headerBackgroundColor: 'var(--surface-2)',
  headerTextColor: 'var(--muted-foreground)',
  oddRowBackgroundColor: 'var(--card)',
  rowHoverColor: 'color-mix(in oklab, var(--accent) 45%, transparent)',
  selectedRowBackgroundColor: 'color-mix(in oklab, var(--accent) 70%, transparent)',
  fontFamily: 'var(--font-sans)',
  fontSize: 13,
  headerFontSize: 13,
  headerFontWeight: 600,
  rowHeight: 40,
  headerHeight: 38,
  wrapperBorderRadius: 'var(--radius)',
  borderRadius: 'var(--radius)',
});
