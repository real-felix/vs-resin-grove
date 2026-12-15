# Changelog

## 1.2.1

- Lower the minimum Vintage Story version to 1.22.0 for both game and survival. The release is built against 1.22.0 so it no longer requires patch 1.22.7.

## 1.2.0

- Right-click a tree tap with a crowbar to pry it out using the vanilla crowbar swing, without chopping the tree.
- Prying drops the tap, any hanging bucket, and whole resin items. On older tapped logs, it restores the grown log in its original orientation.

## 1.1.0

- Attach newly installed taps without replacing the original log, preserving tree geometry and felling behavior.
- Extend the installed tap into thinner trunks and follow the bark surface when a block exposes its shape.
- Keep existing tapped logs, hanging buckets, and resin working after upgrade.

## 1.0.2

- Align hot taps with the jaws of wooden and metal tongs instead of using the generic floating pose.

## 1.0.1

- Separate trees with touching crowns now accept their own taps.
- Resolve trunks downward, including diagonal steps, with ambiguous junctions refused.
- Repair old tap root reservations when their trunk can be identified, preserving buckets and resin.
- Prevent an old reservation from clearing another tap's ownership during removal.

## 1

First public release. Game metadata uses the required semantic version `1.0.0`.

- Build and validate installable ZIPs through GitHub Actions.
- Create draft GitHub releases when matching version tags are pushed.
- Include `modicon.png` and the license in packages when present.

- Follow vanilla resin regrowth intervals by default, including patched per-species values.
- Keep positive `HoursPerResin` settings as explicit overrides; use `null` to follow vanilla.

- Smith two metal tree taps from one ingot.
- Tap living pine and acacia trees, with one tap per connected tree.
- Hang vanilla wooden buckets to collect resin over time.
- Preserve tap ownership and bucket progress through save/reload.
