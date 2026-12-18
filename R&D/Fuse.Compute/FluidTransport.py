"""Isolated equation checks for docs/FluidTransport.md. Requires Python 3 and NumPy."""
import argparse
import math
import numpy as np


class Footprint:
    """Bilinear sample of a z-invariant field. No obstacles or periodic axes."""

    def __init__(self, x, y):
        h, w = x.shape
        self.interior = (x >= 0) & (x <= w - 1) & (y >= 0) & (y <= h - 1)
        x, y = x.clip(0, w - 1), y.clip(0, h - 1)
        i, j = x.astype(int), y.astype(int)
        right, below = (i + 1).clip(max=w - 1), (j + 1).clip(max=h - 1)
        self.indices = ((j, i), (j, right), (below, i), (below, right))
        self.tx, self.ty = x - i, y - j

    def donors(self, field):
        return tuple(field[index] for index in self.indices)

    def sample(self, field):
        a, b, c, d = self.donors(field)
        top = a + self.tx * (b - a)
        bottom = c + self.tx * (d - c)
        return top + self.ty * (bottom - top)


def correct(old, forward, back, reverse):
    candidate = forward + 0.5 * (old - reverse.sample(forward))
    donors = back.donors(old)
    valid = (back.interior & reverse.interior & np.isfinite(candidate)
             & (candidate >= np.minimum.reduce(donors))
             & (candidate <= np.maximum.reduce(donors)))
    return np.where(valid, candidate, forward)


def rotation(size, steps):
    """One exact turn brings a passive scalar back to its initial position."""
    y, x = np.indices((size, size), dtype=float)
    dx, dy = x - (size - 1) / 2, y - (size - 1) / 2
    theta = 2 * math.pi / steps
    # The frozen field is linear: v * dt = theta * (-dy, dx).
    euler = Footprint(x + theta * dy, y - theta * dx)
    # Evaluating it at either midpoint adds the same quadratic term.
    mx, my = x - 0.5 * theta**2 * dx, y - 0.5 * theta**2 * dy
    back = Footprint(mx + theta * dy, my - theta * dx)
    reverse = Footprint(mx - theta * dy, my + theta * dx)

    def blob(px, py, sigma):
        return np.exp(-((dx / size - px)**2 + (dy / size - py)**2) / (2 * sigma**2))

    initial = blob(.22, 0, .036) + .75 * blob(.16, -.09, .018)
    initial /= initial.max()
    first = midpoint = limited = initial
    for _ in range(steps):
        first = euler.sample(first)
        midpoint = back.sample(midpoint)
        limited = correct(limited, back.sample(limited), back, reverse)
        for field in (first, midpoint, limited):
            assert field.min() >= -1e-12 and field.max() <= 1 + 1e-12
    return dict(initial=initial, euler=first, midpoint=midpoint, limited=limited)


def injection(weights, hz, rate=None):
    """One velocity component at rest, constant unit target, no transport or decay."""
    v = 0.
    for w in weights:
        alpha = w if rate is None else -math.expm1(-w * max(rate, 0) / hz)
        v += alpha * (1 - v)
    return v


def controls():
    y, x = np.indices((9, 9), dtype=float)
    dye = np.eye(9)
    for shift in (0., .5, 1.):
        back, reverse = Footprint(x - shift, y), Footprint(x + shift, y)
        fwd = back.sample(dye)
        expected = (1 - shift) * dye + shift * dye[:, np.maximum(np.arange(9) - 1, 0)]
        np.testing.assert_allclose(fwd, expected)
        if shift != .5:
            np.testing.assert_allclose(correct(dye, fwd, back, reverse), fwd)
        else:
            # At (row 4, col 5) both donors are valid. Check the actual correction.
            result = correct(dye, fwd, back, reverse)
            assert result[4, 5] == .375 and result[4, 4] == .75
            # The departure at the left wall is invalid. No correction there.
            np.testing.assert_array_equal(result[:, 0], fwd[:, 0])
            # An isolated impulse would produce a negative value to its left.
            assert result[4, 3] == fwd[4, 3] == 0
    assert injection([0], 60) == injection([1], 60, 0) == 0
    assert injection([1], 60) == 1
    for hz in (30, 60, 120):
        weights = [.1] * (hz // 2)
        assert math.isclose(injection(weights, hz), 1 - .9**len(weights))
        assert math.isclose(injection(weights, hz, 8), 1 - math.exp(-.4))


def patch_estimates():
    # Absolute target, x cells, velocity Forward and Dissipation, density and color Dissipation.
    # Both patches span 12 world units in X. Density Forward is .9, color Forward is 1.
    print("patch             speed   velocity   density   color   dye travel (0.5 s)")
    for label, target, cells, forward, dv, dr, dc in (
            ("Dissolve", 10.33, 128, 1, .25, .44, .46),
            ("Glowing", 10.33, 256, .97, .99, .93, .9404),
            ("Glowing trial", 14.5, 256, .97, .14, .16, .16)):
        step = 6 / 60
        speed = target * 6 * 12 / cells
        keep = 1 - dv * forward * step
        # A uniform velocity and a passive tracer after leaving the source.
        travel = speed * .9 / 60 * sum(keep**i for i in range(30))
        print(f"{label:16} {speed:.3f}   {keep**30:.4f}     "
              f"{(1 - dr * .9 * step)**30:.4f}    {(1 - dc * step)**30:.4f}  {travel:.3f}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--save", help="Optional .npz file with the 96 x 96 reference fields")
    args = parser.parse_args()
    controls()
    print("grid steps method   peak    relative-L2  sum/initial")
    for size, steps in ((64, 180), (96, 180), (128, 180), (96, 360)):
        fields = rotation(size, steps)
        initial = fields["initial"]
        for name, field in fields.items():
            error = math.sqrt(((field - initial)**2).sum() / (initial**2).sum())
            print(f"{size:4} {steps:5} {name:8} {field.max():.4f}  {error:.4f}       {field.sum()/initial.sum():.4f}")
        if args.save and (size, steps) == (96, 180):
            np.savez_compressed(args.save, **fields)

    print("steps/s  mask (duration)    Normal   rate=8/s")
    for hz in (30, 60, 120):
        for label, weights in (("core (1 step)", [1.]), ("edge (0.5 s)", [.1] * (hz // 2)),
                               ("core (0.1 s)", [1.] * (hz // 10))):
            print(f"{hz:7}  {label:18} {injection(weights, hz):.4f}   {injection(weights, hz, 8):.4f}")
    patch_estimates()


if __name__ == "__main__":
    main()
