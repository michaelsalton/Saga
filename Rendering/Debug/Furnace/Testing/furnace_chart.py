# Charts the CSVs written by Saga's Measure Furnace button.
# usage: py furnace_chart.py [csv ...] [--roughness 0.2] [--out folder]
# with no csv arguments, every furnace-environment measurement in the Captures folder is read
#
# Each fix corrects one material along one axis, so each gets its own chart:
#   furnace_multiscatter.png    metal, by roughness: single scattering loses energy that grows with roughness
#   furnace_energy_balance.png  dielectric, by view angle: diffuse and specular double count as Fresnel rises toward grazing
#   furnace_overview.png        every sphere and view angle, fixes off and on, as deviation from the sky
# Two runs are enough: all fixes on, and all fixes off. A run with only one fix off is used instead where present,
# since it isolates that fix exactly.

import argparse
import csv
import glob
import os
from collections import defaultdict

import matplotlib

# no window: charts go straight to PNG
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.colors import LinearSegmentedColormap, TwoSlopeNorm

CAPTURES_FOLDER = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Captures"))

SURFACE = "#fcfcfb"
TEXT_PRIMARY = "#0b0b0b"
TEXT_SECONDARY = "#52514e"
TEXT_MUTED = "#8a8984"
GRIDLINE = "#e4e3df"

FIXED_COLOUR = "#2a78d6"
UNFIXED_COLOUR = "#eb6834"
# the unfixed line's error, shaded between it and the sky, in the unfixed series' hue
ERROR_FILL = "#eb683433"

# cool for energy lost, warm for energy gained, neutral gray for exactly the sky
DIVERGING = LinearSegmentedColormap.from_list("furnace", ["#1c5cab", "#f0efec", "#c0302f"])

# (multiscatter, energyBalance)
ALL_ON = (1, 1)
ALL_OFF = (0, 0)
MULTISCATTER_OFF_ONLY = (0, 1)
ENERGY_BALANCE_OFF_ONLY = (1, 0)


def load_samples(paths):
    # oldest first, so a later measurement of the same state and sphere replaces an earlier one
    paths = sorted(paths, key=os.path.getmtime)
    samples = {}
    for path in paths:
        with open(path, newline="") as handle:
            walk_index = defaultdict(int)
            for row in csv.DictReader(handle):
                state = (int(row["multiscatter"]), int(row["energyBalance"]))
                index = walk_index[row["sphere"]]
                walk_index[row["sphere"]] += 1
                samples[(state, row["sphere"], index)] = {
                    "state": state,
                    "metallic": float(row["metallic"]),
                    "roughness": float(row["roughness"]),
                    # position along the face-on-to-rim walk; N·V at a given position varies a little between spheres
                    "walk": index,
                    "NdotV": float(row["NdotV"]),
                    "luminance": float(row["luminance"]),
                }
    return list(samples.values())


def select(samples, state, metallic):
    return [sample for sample in samples if sample["state"] == state and sample["metallic"] == metallic]


def first_measured(samples, metallic, states):
    for state in states:
        if select(samples, state, metallic):
            return state
    return None


def state_name(state):
    return {
        ALL_ON: "all fixes on",
        ALL_OFF: "all fixes off",
        MULTISCATTER_OFF_ONLY: "multiscatter off only",
        ENERGY_BALANCE_OFF_ONLY: "energy balance off only",
    }[state]


def style_axes(axes):
    axes.set_facecolor(SURFACE)
    axes.grid(True, color=GRIDLINE, linewidth=1, linestyle="-")
    axes.set_axisbelow(True)
    for side in ("top", "right"):
        axes.spines[side].set_visible(False)
    for side in ("left", "bottom"):
        axes.spines[side].set_color(GRIDLINE)
    axes.tick_params(colors=TEXT_SECONDARY, labelsize=9)


def draw_line(axes, xs, ys, colour, label):
    axes.plot(xs, ys, color=colour, linewidth=2, solid_capstyle="round", solid_joinstyle="round", label=label)
    # surface-coloured ring keeps the dots readable where the line crosses the reference
    axes.plot(xs, ys, linestyle="none", marker="o", markersize=6, markerfacecolor=colour, markeredgecolor=SURFACE, markeredgewidth=2)


def end_label(axes, x, y, text):
    # direct label in text ink; the series colour beside it carries identity
    axes.annotate(text, (x, y), xytext=(10, 0), textcoords="offset points", va="center", fontsize=9, color=TEXT_PRIMARY,
                  bbox={"boxstyle": "square,pad=0.15", "facecolor": SURFACE, "edgecolor": "none"})


def titles(figure, title, subtitle):
    figure.suptitle(title, x=0.08, y=0.965, ha="left", va="top", color=TEXT_PRIMARY, fontsize=14)
    figure.text(0.08, 0.905, subtitle, ha="left", va="top", color=TEXT_SECONDARY, fontsize=9)


def footnote(figure, text):
    figure.text(0.08, 0.03, text, ha="left", va="bottom", color=TEXT_MUTED, fontsize=8)


def save(figure, path):
    figure.savefig(path, dpi=200, facecolor=SURFACE)
    plt.close(figure)
    print(f"wrote {path}")


def face_on_by_roughness(samples):
    # the most face-on sample per sphere, the one least affected by Fresnel, so the line isolates roughness
    best = {}
    for sample in samples:
        current = best.get(sample["roughness"])
        if current is None or sample["NdotV"] > current["NdotV"]:
            best[sample["roughness"]] = sample
    roughnesses = sorted(best)
    return roughnesses, [best[roughness]["luminance"] for roughness in roughnesses]


def chart_multiscatter(samples, out_folder):
    # energy balance has no effect on metals, which have no diffuse, so all-off isolates multiscatter for them too
    off_state = first_measured(samples, 1.0, [MULTISCATTER_OFF_ONLY, ALL_OFF])
    if off_state is None or not select(samples, ALL_ON, 1.0):
        print("skipped furnace_multiscatter.png: needs an all-on run and an all-off (or multiscatter-off) run")
        return

    roughnesses, fixed = face_on_by_roughness(select(samples, ALL_ON, 1.0))
    off_roughnesses, unfixed = face_on_by_roughness(select(samples, off_state, 1.0))

    figure, axes = plt.subplots(figsize=(10, 5.6), facecolor=SURFACE)
    style_axes(axes)
    axes.axhline(1.0, color=TEXT_SECONDARY, linewidth=1)
    axes.fill_between(off_roughnesses, unfixed, 1.0, color=ERROR_FILL, linewidth=0)
    draw_line(axes, off_roughnesses, unfixed, UNFIXED_COLOUR, "Single scattering only")
    draw_line(axes, roughnesses, fixed, FIXED_COLOUR, "With multiscatter compensation")
    end_label(axes, off_roughnesses[-1], unfixed[-1], f"Single scattering only  {unfixed[-1]:.3f}")
    end_label(axes, roughnesses[-1], fixed[-1], f"Compensated  {fixed[-1]:.3f}")

    # the shaded gap is the point of the chart, so it's labelled where it's widest
    widest = max(range(len(unfixed)), key=lambda i: 1.0 - unfixed[i])
    lost = 1.0 - unfixed[widest]
    axes.annotate(f"{lost:.0%} of the light lost\nat roughness {off_roughnesses[widest]:.1f}",
                  (off_roughnesses[widest], (1.0 + unfixed[widest]) / 2), xytext=(-12, 0), textcoords="offset points",
                  ha="right", va="center", fontsize=9, color=TEXT_SECONDARY)

    axes.set_xlim(-0.03, 1.45)
    axes.set_xticks([0.0, 0.2, 0.4, 0.6, 0.8, 1.0])
    axes.set_ylim(min(unfixed + [1.0]) - 0.05, 1.05)
    axes.set_xlabel("Roughness (0 is clamped to 0.08 in the shader)", color=TEXT_SECONDARY, fontsize=9)
    axes.set_ylabel("Reflected radiance (sky = 1)", color=TEXT_SECONDARY, fontsize=9)
    titles(figure, "Metal: multiscatter compensation",
           "White metal spheres in a white furnace, face-on. Should match the sky; single-scattering GGX loses the light that bounces between microfacets.")
    footnote(figure, f"Runs: {state_name(ALL_ON)} vs {state_name(off_state)}. Energy balance doesn't affect metals, which have no diffuse.")
    figure.subplots_adjust(left=0.08, right=0.97, top=0.84, bottom=0.16)
    save(figure, os.path.join(out_folder, "furnace_multiscatter.png"))


def chart_energy_balance(samples, roughness, out_folder):
    # multiscatter barely touches dielectrics, whose 4% specular leaves little to compensate, so all-off is close to isolating energy balance
    off_state = first_measured(samples, 0.0, [ENERGY_BALANCE_OFF_ONLY, ALL_OFF])
    if off_state is None or not select(samples, ALL_ON, 0.0):
        print("skipped furnace_energy_balance.png: needs an all-on run and an all-off (or energy-balance-off) run")
        return

    measured = sorted({sample["roughness"] for sample in samples if sample["metallic"] == 0.0})
    nearest = min(measured, key=lambda value: abs(value - roughness))

    def walk(state):
        # face-on first, so the last point is the grazing one at the right of the reversed axis
        points = sorted(((sample["NdotV"], sample["luminance"]) for sample in select(samples, state, 0.0)
                         if sample["roughness"] == nearest), reverse=True)
        return [point[0] for point in points], [point[1] for point in points]

    fixed_angles, fixed = walk(ALL_ON)
    unfixed_angles, unfixed = walk(off_state)

    figure, axes = plt.subplots(figsize=(10, 5.6), facecolor=SURFACE)
    style_axes(axes)
    axes.axhline(1.0, color=TEXT_SECONDARY, linewidth=1)
    axes.fill_between(unfixed_angles, unfixed, 1.0, color=ERROR_FILL, linewidth=0)
    draw_line(axes, unfixed_angles, unfixed, UNFIXED_COLOUR, "Diffuse fixed at 1 − F0")
    draw_line(axes, fixed_angles, fixed, FIXED_COLOUR, "Diffuse scaled by 1 − specular albedo")
    end_label(axes, unfixed_angles[-1], unfixed[-1], f"Without balance  {unfixed[-1]:.3f}")
    end_label(axes, fixed_angles[-1], fixed[-1], f"Balanced  {fixed[-1]:.3f}")

    gained = unfixed[-1] - 1.0
    axes.annotate(f"{gained:+.1%}: light reflected by the\nspecular lobe counted again as diffuse",
                  (unfixed_angles[-1], (1.0 + unfixed[-1]) / 2), xytext=(-12, 0), textcoords="offset points",
                  ha="right", va="center", fontsize=9, color=TEXT_SECONDARY)

    lowest = min(unfixed + fixed + [1.0])
    highest = max(unfixed + fixed + [1.0])
    padding = (highest - lowest) * 0.15
    grazing = min(unfixed_angles + fixed_angles)
    # room past the grazing end for the direct labels, with ticks only where there's data
    axes.set_xlim(1.02, grazing - 0.3)
    axes.set_xticks([tick / 10 for tick in range(10, int(round(grazing * 10)) - 1, -1)])
    axes.set_ylim(lowest - padding, highest + padding)
    axes.set_xlabel("N·V (1 = face-on, toward 0 = grazing)", color=TEXT_SECONDARY, fontsize=9)
    axes.set_ylabel("Reflected radiance (sky = 1)", color=TEXT_SECONDARY, fontsize=9)
    titles(figure, f"Dielectric: diffuse/specular energy balance, roughness {nearest:.1f}",
           "From the centre of a white dielectric sphere to its rim. Fresnel sends more light into specular toward grazing, which diffuse has to give up.")
    footnote(figure, f"Runs: {state_name(ALL_ON)} vs {state_name(off_state)}."
             + (" Multiscatter is also off in that run; on a 4% dielectric it changes the result by well under 1%." if off_state == ALL_OFF else ""))
    figure.subplots_adjust(left=0.08, right=0.97, top=0.84, bottom=0.16)
    save(figure, os.path.join(out_folder, "furnace_energy_balance.png"))


def deviation_grid(samples):
    # rows are roughness (smooth at the bottom), columns the face-on-to-rim walk; each cell is radiance minus the sky
    roughnesses = sorted({sample["roughness"] for sample in samples})
    walks = sorted({sample["walk"] for sample in samples})
    grid = [[float("nan")] * len(walks) for _ in roughnesses]
    angles = defaultdict(list)
    for sample in samples:
        grid[roughnesses.index(sample["roughness"])][walks.index(sample["walk"])] = sample["luminance"] - 1.0
        angles[sample["walk"]].append(sample["NdotV"])
    mean_angles = [sum(angles[walk]) / len(angles[walk]) for walk in walks]
    return roughnesses, mean_angles, grid


def chart_overview(samples, out_folder):
    rows = [(ALL_OFF, "Fixes off"), (ALL_ON, "Fixes on")]
    columns = [(0.0, "Dielectric"), (1.0, "Metal")]
    if not all(select(samples, state, metallic) for state, _ in rows for metallic, _ in columns):
        print("skipped furnace_overview.png: needs an all-on run and an all-off run")
        return

    figure = plt.figure(figsize=(11, 8.6), facecolor=SURFACE)
    # heatmap, colour bar, spacer, heatmap, colour bar: each material's bar sits in its own column instead of being squeezed out of the panels
    layout = figure.add_gridspec(2, 5, width_ratios=[1, 0.045, 0.22, 1, 0.045], left=0.07, right=0.92, top=0.86, bottom=0.08,
                                 hspace=0.3, wspace=0.06)
    axes_grid = [[figure.add_subplot(layout[row, column]) for column in (0, 3)] for row in (0, 1)]
    colour_bar_axes = [figure.add_subplot(layout[:, column]) for column in (1, 4)]
    for column, (metallic, material_title) in enumerate(columns):
        grids = {state: deviation_grid(select(samples, state, metallic)) for state, _ in rows}
        # one scale per material, shared by its off and on panels: a dielectric's 8% would vanish on the metal's 55% scale,
        # and symmetric about zero so the same colour depth means the same error whether lost or gained
        extent = max(abs(value) for _, _, grid in grids.values() for row in grid for value in row if value == value)
        extent = max(extent, 0.01)
        norm = TwoSlopeNorm(vcenter=0.0, vmin=-extent, vmax=extent)

        for row_index, (state, row_title) in enumerate(rows):
            axes = axes_grid[row_index][column]
            roughnesses, mean_angles, grid = grids[state]
            image = axes.imshow(grid, origin="lower", cmap=DIVERGING, norm=norm, aspect="auto", interpolation="nearest")
            # surface-coloured gaps between cells, so neighbouring values stay separate marks
            axes.set_xticks([index - 0.5 for index in range(len(mean_angles) + 1)], minor=True)
            axes.set_yticks([index - 0.5 for index in range(len(roughnesses) + 1)], minor=True)
            axes.grid(which="minor", color=SURFACE, linewidth=2)
            axes.tick_params(which="minor", length=0)
            for side in axes.spines.values():
                side.set_visible(False)

            axes.set_title(f"{material_title}, {row_title.lower()}", color=TEXT_PRIMARY, fontsize=11, loc="left")
            axes.set_yticks(range(len(roughnesses))[::2])
            axes.set_yticklabels([f"{value:.1f}" for value in roughnesses][::2])
            axes.set_xticks(range(len(mean_angles)))
            axes.set_xticklabels([f"{value:.1f}" for value in mean_angles])
            axes.tick_params(colors=TEXT_SECONDARY, labelsize=8)
            if column == 0:
                axes.set_ylabel("Roughness", color=TEXT_SECONDARY, fontsize=9)
            if row_index == 1:
                axes.set_xlabel("N·V (face-on → rim)", color=TEXT_SECONDARY, fontsize=9)

        colour_bar = figure.colorbar(image, cax=colour_bar_axes[column])
        colour_bar.set_label("Radiance − sky (blue lost, red gained)", color=TEXT_SECONDARY, fontsize=8)
        colour_bar.ax.tick_params(colors=TEXT_SECONDARY, labelsize=8)
        colour_bar.outline.set_visible(False)

    figure.suptitle("White furnace: every sphere and view angle", x=0.06, y=0.975, ha="left", va="top", color=TEXT_PRIMARY, fontsize=14)
    figure.text(0.06, 0.935, "Gray is exactly the sky, energy conserved. Each material has its own colour scale, shared between its off and on panels.",
                ha="left", va="top", color=TEXT_SECONDARY, fontsize=9)
    save(figure, os.path.join(out_folder, "furnace_overview.png"))


def main():
    parser = argparse.ArgumentParser(description="Chart Saga furnace measurements.")
    parser.add_argument("csv", nargs="*", help="measurement CSVs; defaults to every FurnaceMeasure_Furnace_*.csv in Captures")
    parser.add_argument("--roughness", type=float, default=0.2,
                        help="dielectric roughness for the energy-balance chart; 0.2 matches the close-up sphere")
    parser.add_argument("--out", default=CAPTURES_FOLDER, help="folder for the PNGs")
    arguments = parser.parse_args()

    # furnace runs only: the charts measure against sky = 1, which an HDRI's spheres have no reason to match
    paths = arguments.csv or glob.glob(os.path.join(CAPTURES_FOLDER, "FurnaceMeasure_Furnace_*.csv"))
    if not paths:
        raise SystemExit(f"no FurnaceMeasure_Furnace_*.csv found in {CAPTURES_FOLDER}")

    samples = load_samples(paths)
    measured = sorted({sample["state"] for sample in samples}, reverse=True)
    print(f"{len(paths)} file(s), {len(samples)} samples, runs: {', '.join(state_name(state) for state in measured)}")

    chart_multiscatter(samples, arguments.out)
    chart_energy_balance(samples, arguments.roughness, arguments.out)
    chart_overview(samples, arguments.out)


if __name__ == "__main__":
    main()
