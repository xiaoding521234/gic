#!/usr/bin/env python3
"""Bake the small, periodic data masks for the Starfell Lake materials (numpy + Pillow)."""

import argparse
from pathlib import Path

import numpy as np
from PIL import Image


OUT = Path(__file__).resolve().parents[1] / "Assets/Art/Battle/Textures"


def grid(size):
    v = (np.arange(size, dtype=np.float32) + 0.5) / size
    return np.meshgrid(v, v)


def smooth(lo, hi, value):
    t = np.clip((value - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def noise(x, y, nx, ny, seed):
    samples = np.random.default_rng(seed).random((ny, nx), dtype=np.float32)
    u, v = x * nx, y * ny
    i, j = np.floor(u).astype(int), np.floor(v).astype(int)
    a, b = smooth(0, 1, u - i), smooth(0, 1, v - j)
    s = samples[j % ny, i % nx] * (1 - a) + samples[j % ny, (i + 1) % nx] * a
    t = samples[(j + 1) % ny, i % nx] * (1 - a) + samples[(j + 1) % ny, (i + 1) % nx] * a
    return s * (1 - b) + t * b


def stamp(canvas, x, y, length, width, angle, strength):
    size = len(canvas)
    extent = int(np.ceil(length + width + 1))
    ix = np.arange(int(x) - extent, int(x) + extent + 1)
    iy = np.arange(int(y) - extent, int(y) + extent + 1)
    dx, dy = np.meshgrid(ix - x, iy - y)
    c, s = np.cos(angle), np.sin(angle)
    u = (dx * c + dy * s) / length
    v = (-dx * s + dy * c) / width
    ink = 1 - smooth(0.04, 1.1, u * u + v * v)
    index = np.ix_(iy % size, ix % size)
    canvas[index] = np.maximum(canvas[index], ink * strength)


def brushes(size, count, seed, length, width, heading):
    rng = np.random.default_rng(seed)
    canvas = np.zeros((size, size), dtype=np.float32)
    for _ in range(count):
        x, y = rng.uniform(0, size, 2)
        angle = heading + rng.uniform(-0.9, 0.9)
        stamp(canvas, x, y, rng.uniform(*length), rng.uniform(*width), angle, rng.uniform(0.26, 0.99))
    return canvas


def save(name, *channels):
    pixels = np.rint(np.clip(np.stack(channels, axis=-1), 0, 1) * 255).astype(np.uint8)
    Image.fromarray(pixels).save(OUT / f"stellarlake_{name}_mask.png", optimize=True)


def meadow():
    size = 512
    x, y = grid(size)
    fine = noise(x, y, 37, 26, 104)
    wisps = noise(x, y, 19, 9, 22)
    tone = 0.51 + (noise(x, y, 11, 13, 18) - 0.5) * 0.38 + (fine - 0.5) * 0.13
    shadows = brushes(size, 1900, 90, (3, 9), (0.7, 2.8), -0.9) * (0.25 + wisps * 0.61)
    sunlight = brushes(size, 1150, 91, (2.8, 8), (0.6, 2.4), -0.82) * (0.30 + fine * 0.70)
    save("meadow", tone, shadows, sunlight)


def flagstone():
    x, y = grid(512)
    wx = (x + 0.030 * (noise(x, y, 13, 10, 40) - 0.5)) % 1
    wy = (y + 0.021 * (noise(x, y, 8, 19, 41) - 0.5)) % 1
    rng = np.random.default_rng(47)
    relief = np.zeros_like(x)
    joint = np.zeros_like(x)
    frost = np.zeros_like(x)
    brush = (noise(x, y, 21, 17, 33) - 0.5) * 0.17 + (noise(x, y, 54, 33, 32) - 0.5) * 0.09
    lichen = smooth(0.62, 0.95, noise(x, y, 32, 37, 31))
    count_y = 7
    for row in range(count_y):
        hit_row = np.floor(wy * count_y) == row
        segments = rng.uniform(0.62, 1.55, 7)
        stops = np.concatenate(([0], np.cumsum(segments / sum(segments))))
        along = (wx + rng.uniform(-0.033, 0.033) + (row % 2) * 0.062) % 1
        for col, (lo, hi) in enumerate(zip(stops, stops[1:])):
            hit = hit_row & (along >= lo) & (along < hi)
            u = (along - lo) / (hi - lo) - 0.5
            v = wy * count_y - row - 0.5
            r = rng.uniform(0.11, 0.21)
            a, b = np.abs(u) - 0.48 + r, np.abs(v) - 0.47 + r
            edge = r - np.hypot(np.maximum(a, 0), np.maximum(b, 0)) - np.minimum(np.maximum(a, b), 0)
            bevel = smooth(0.02, 0.22, edge)
            facing = np.clip(v * 1.15 - u * 0.40, -0.66, 0.66)
            relief[hit] = (rng.uniform(0.38, 0.76) + brush + facing * 0.09
                           + (1 - bevel) * (facing * 0.74 - 0.04))[hit]
            joint[hit] = ((1 - smooth(-0.012, 0.083, edge)) * (0.75 + lichen * 0.16))[hit]
            frost[hit] = (lichen * bevel * rng.uniform(0.28, 0.79) + np.maximum(0, facing) * (1 - bevel) * 0.34)[hit]
    save("flagstone", relief, joint, frost)


def cell_field(x, y, nx, ny, seed, jitter=0.66):
    rng = np.random.default_rng(seed)
    points = rng.uniform(0.5 - jitter * 0.5, 0.5 + jitter * 0.5, (ny, nx, 2))
    shade = rng.uniform(0.18, 0.91, (ny, nx))
    u, v = x * nx, y * ny
    i, j = np.floor(u).astype(int), np.floor(v).astype(int)
    first = np.full_like(x, 50)
    second = np.full_like(x, 51)
    offset_x, offset_y, tone = (np.zeros_like(x) for _ in range(3))
    for dy in range(-1, 2):
        for dx in range(-1, 2):
            ix, iy = i + dx, j + dy
            sx, sy = ix % nx, iy % ny
            a = u - ix - points[sy, sx, 0]
            b = v - iy - points[sy, sx, 1]
            d = a * a + b * b
            closest = d < first
            second = np.where(closest, first, np.minimum(second, d))
            first = np.minimum(first, d)
            offset_x = np.where(closest, a, offset_x)
            offset_y = np.where(closest, b, offset_y)
            tone = np.where(closest, shade[sy, sx], tone)
    return np.sqrt(first), np.sqrt(second) - np.sqrt(first), offset_x, offset_y, tone


def cobble():
    x, y = grid(512)
    warp = 0.034 * (noise(x, y, 15, 21, 50) - 0.5)
    area, edge, u, v, stone = cell_field(x + warp, y - warp * 0.69, 7, 6, 51)
    bevel = smooth(0.03, 0.24, edge)
    light = np.clip(v * 0.70 - u * 0.55, -0.65, 0.65)
    veins = noise(x + 0.009 * np.sin(2 * np.pi * y), y, 20, 31, 52)
    relief = 0.36 + 0.36 * stone + (veins - 0.5) * 0.30 + light * (0.14 + (1 - bevel) * 0.54)
    joints = 0.88 * (1 - smooth(0.015, 0.105, edge + np.maximum(0, area - 0.65) * (-0.12)))
    fleck = smooth(0.50, 0.91, veins) * bevel * (0.8 - stone * 0.55)
    save("cobble", relief, joints, fleck)


def silt():
    size = 512
    x, y = grid(size)
    streaks = noise(x, y, 8, 29, 60)
    tone = 0.23 + 0.41 * noise(x, y, 13, 13, 61) + 0.23 * streaks + 0.10 * noise(x, y, 57, 41, 62)
    gravel = brushes(size, 850, 63, (1.1, 5.0), (0.7, 2.5), 0.37) * (0.38 + streaks * 0.62)
    paint = brushes(size, 500, 64, (1.4, 6.5), (0.7, 2.4), 0.40)
    save("silt", tone, gravel, paint)


def geology():
    size = 512
    x, y = grid(size)
    wx = x + 0.065 * (noise(x, y, 9, 8, 170) - 0.5)
    wy = y + 0.038 * (noise(x, y, 12, 11, 171) - 0.5)
    # Slanted facets, with discontinuous seams rather than uniform polygon outlines.
    _, edge, u, v, slate = cell_field(wx + wy, wy, 5, 9, 172, jitter=0.86)
    stratum = noise(wx + wy, wy, 5, 24, 173)
    fine = noise(x, y, 62, 51, 174)
    tone = 0.23 + slate * 0.46 + stratum * 0.26 + (fine - 0.5) * 0.11
    tone += np.clip(v * 0.21 - u * 0.14, -0.12, 0.12)
    fissures = (1 - smooth(0.014, 0.108, edge)) * smooth(0.29, 0.83, stratum) * 0.85
    deposits = noise(x, y, 9, 11, 175)
    grains = brushes(size, 1050, 176, (1.7, 6.5), (1.1, 4.6), -0.55)
    gravel = grains * (0.26 + 0.74 * smooth(0.16, 0.82, deposits))
    moss = smooth(0.31, 0.71, deposits * 0.60 + noise(wx, wy, 25, 31, 177) * 0.28 + fine * 0.12)
    save("geology", tone, fissures, gravel, moss)


def lake():
    size = 512
    x, y = grid(size)
    broad = noise(x, y, 4, 7, 80)
    curl = 0.088 * (noise(x, y, 7, 6, 81) - 0.5)
    _, ridge, _, _, _ = cell_field(x + curl, y - curl * 0.66, 6, 8, 82)
    caustic = (1 - smooth(0.010, 0.119, ridge)) * (0.40 + broad * 0.60)

    rng = np.random.default_rng(83)
    threads = np.zeros_like(x)
    for _ in range(72):
        a, b = rng.uniform(0, size, 2)
        span = rng.uniform(5, 42)
        width = rng.uniform(1.05, 4.4)
        strength = rng.uniform(0.45, 1.0)
        angle = rng.uniform(0.04, 0.53)
        bow = rng.uniform(-0.14, 0.14) * span
        segments = max(5, int(span / 2))
        for t in np.linspace(-1, 1, segments):
            w = width * (0.19 + 0.81 * np.cos(t * np.pi * 0.5))
            stamp(threads, a + t * span, b + t * np.tan(angle) * span + bow * t * t,
                  max(2.1, span / segments * 2.5), w, angle, strength * np.sqrt(1.01 - t * t))
    flow = broad * 0.66 + 0.34 * noise(x, y, 6, 14, 84)
    _, split, _, _, polarity = cell_field(x + curl * 0.31, y, 4, 4, 85, jitter=0.83)
    crack = (1 - smooth(0.005, 0.048, split)) * smooth(0.2, 0.65, polarity * 0.7 + broad * 0.35)
    save("lake", caustic, threads, flow, crack)


if __name__ == "__main__":
    bakes = {func.__name__: func for func in (meadow, flagstone, cobble, silt, lake, geology)}
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--only", choices=bakes, help="Bake just one mask")
    args = parser.parse_args()
    for bake in (bakes[args.only],) if args.only else bakes.values():
        bake()
