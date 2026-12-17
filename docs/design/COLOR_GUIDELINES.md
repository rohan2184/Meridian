# Meridian color guidelines

**Approved for Stage 12.** Use grayscale for ordinary operation. Reserve color for conditions that need attention. These tokens describe visual roles independently of layout.

## Palette

| Role | Dark theme | Light theme |
| --- | --- | --- |
| Window | `#090909` | `#F5F5F5` |
| Card | `#171717` | `#FFFFFF` |
| Raised surface or hover | `#262626` | `#E8E8E8` |
| Decorative divider | `#383838` | `#D9D9D9` |
| Interactive outline | `#8C8C8C` | `#737373` |
| Main text and values | `#FAFAFA` | `#111111` |
| Secondary text | `#BDBDBD` | `#525252` |
| Inactive label | `#A3A3A3` | `#636363` |
| Selected fill / text | `#FFFFFF` / `#000000` | `#000000` / `#FFFFFF` |
| Warning text and icon / surface | `#FFC15C` / `#33230B` | `#804000` / `#FFF3D6` |
| Error text and icon / surface | `#FF8585` / `#391717` | `#A31320` / `#FFECEC` |

## State rules

- **Normal.** Keep connected, verified, charging, completed and active profiles monochrome. Use a check, a label or inverted fill. Avoid green success badges and blue accents.
- **Neutral.** Show read-only operation, missing sensors and unavailable features in gray with a reason. Use an em dash for missing data. Reserve zero for a measured zero.
- **Warning.** Use amber for stale data, recovery in progress or a verified threshold crossing. Pair a warning icon with a short explanation and the next action.
- **Error.** Use red for a failed operation, lost connection or unresolved hardware fault. Identify the affected control and recovery step. Keep unrelated readings neutral.
- **Charts.** Differentiate series through line patterns, labels and markers. Use amber or red only for verified warning or error intervals. Do not infer danger from utilization alone.
- **Exceptions.** Preserve native Windows accessibility colors in high contrast. Any additional hue needs a documented functional reason and a non-color cue.

## Interaction and review

Use a two-tone black and white focus ring so keyboard focus stays visible on both selected and unselected controls. Keep links underlined. Use borders, icons and words alongside color. Avoid decorative gradients, tinted shadows and colored glows.

Target at least 4.5:1 contrast for text and 3:1 for essential outlines and indicators. Check both themes, Windows high contrast, keyboard navigation and 100–200% scaling. Review normal, stale, disconnected, pending and failed states before accepting the layout.
