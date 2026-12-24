"""
Deterministic 3D Perlin-Worley Volume Noise + 2D Blue Noise generator for RescueSmoke V5.
Outputs:
  - smoke_noise_3d.raw : 64x64x64 RGBA8 (1,048,576 bytes, z-major, tileable in 3D)
      R: Perlin-Worley main billow (cauliflower body)
      G: Mid-frequency inverted Worley (freq 8, billowing lobes & crevices)
      B: High-frequency inverted Worley (freq 16, wispy edges & fine detail)
      A: Low-frequency smooth Perlin (freq 4, domain warp)
  - blue_noise_64.png  : 64x64 RGBA8 tileable blue-noise dithering texture
"""
import os
import sys
import numpy as np
from PIL import Image


def tileable_worley_3d(size: int, freq: int, seed: int) -> np.ndarray:
    """Compute 3D tileable inverted Worley noise (1 at cell centers, 0 at cell borders)."""
    rng = np.random.default_rng(seed)
    # Random feature point offset in [0, 1) per cell in freq x freq x freq grid
    pts = rng.random((freq, freq, freq, 3), dtype=np.float32)

    # Grid coordinates of every voxel in cell space [0, freq)
    coords = (np.arange(size, dtype=np.float32) + 0.5) * (freq / float(size))
    cz, cy, cx = np.meshgrid(coords, coords, coords, indexing="ij")
    iz = np.floor(cz).astype(np.int32)
    iy = np.floor(cy).astype(np.int32)
    ix = np.floor(cx).astype(np.int32)
    fz = cz - iz
    fy = cy - iy
    fx = cx - ix

    min_d2 = np.full((size, size, size), 10.0, dtype=np.float32)
    for dz in (-1, 0, 1):
        nz = (iz + dz) % freq
        for dy in (-1, 0, 1):
            ny = (iy + dy) % freq
            for dx in (-1, 0, 1):
                nx = (ix + dx) % freq
                p = pts[nz, ny, nx]  # (size, size, size, 3)
                ddz = (dz + p[..., 0]) - fz
                ddy = (dy + p[..., 1]) - fy
                ddx = (dx + p[..., 2]) - fx
                d2 = ddz * ddz + ddy * ddy + ddx * ddx
                np.minimum(min_d2, d2, out=min_d2)

    d = np.sqrt(np.clip(min_d2, 0.0, 1.5))
    inv = np.clip(1.0 - d, 0.0, 1.0)
    return inv


def tileable_value_noise_3d(size: int, freq: int, seed: int) -> np.ndarray:
    """Smooth tileable 3D value noise with quintic Hermite interpolation."""
    rng = np.random.default_rng(seed)
    grid = rng.random((freq, freq, freq), dtype=np.float32)

    coords = (np.arange(size, dtype=np.float32) + 0.5) * (freq / float(size))
    cz, cy, cx = np.meshgrid(coords, coords, coords, indexing="ij")
    iz = np.floor(cz).astype(np.int32)
    iy = np.floor(cy).astype(np.int32)
    ix = np.floor(cx).astype(np.int32)
    fz = cz - iz
    fy = cy - iy
    fx = cx - ix

    # Quintic smoothstep
    uz = fz * fz * fz * (fz * (fz * 6.0 - 15.0) + 10.0)
    uy = fy * fy * fy * (fy * (fy * 6.0 - 15.0) + 10.0)
    ux = fx * fx * fx * (fx * (fx * 6.0 - 15.0) + 10.0)

    iz0, iz1 = iz % freq, (iz + 1) % freq
    iy0, iy1 = iy % freq, (iy + 1) % freq
    ix0, ix1 = ix % freq, (ix + 1) % freq

    c000 = grid[iz0, iy0, ix0]
    c001 = grid[iz0, iy0, ix1]
    c010 = grid[iz0, iy1, ix0]
    c011 = grid[iz0, iy1, ix1]
    c100 = grid[iz1, iy0, ix0]
    c101 = grid[iz1, iy0, ix1]
    c110 = grid[iz1, iy1, ix0]
    c111 = grid[iz1, iy1, ix1]

    c00 = c000 * (1.0 - ux) + c001 * ux
    c01 = c010 * (1.0 - ux) + c011 * ux
    c10 = c100 * (1.0 - ux) + c101 * ux
    c11 = c110 * (1.0 - ux) + c111 * ux

    c0 = c00 * (1.0 - uy) + c01 * uy
    c1 = c10 * (1.0 - uy) + c11 * uy

    return c0 * (1.0 - uz) + c1 * uz


def generate_blue_noise_2d(size: int = 64, seed: int = 20261222) -> np.ndarray:
    """Generate a high-quality tileable 2D blue-noise texture via FFT high-pass ranking."""
    rng = np.random.default_rng(seed)
    # Start from white noise and iteratively push energy into high frequencies (tileable)
    img = rng.random((size, size), dtype=np.float64)
    fy = np.fft.fftfreq(size)[:, None]
    fx = np.fft.fftfreq(size)[None, :]
    r2 = fx * fx + fy * fy
    # High-pass filter emphasizing blue-noise spectrum
    hp = 1.0 - np.exp(-r2 / (0.14 * 0.14))
    hp[0, 0] = 0.0

    for _ in range(18):
        spec = np.fft.fft2(img)
        filtered = np.fft.ifft2(spec * hp).real
        # Rank-equalize back to uniform [0, 1)
        order = np.argsort(filtered.ravel())
        ranks = np.empty_like(order, dtype=np.float64)
        ranks[order] = (np.arange(order.size, dtype=np.float64) + 0.5) / float(order.size)
        img = ranks.reshape((size, size))

    return np.clip(img * 255.0, 0.0, 255.0).astype(np.uint8)


def main():
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "."
    os.makedirs(out_dir, exist_ok=True)
    size = 64

    print("Generating 64^3 3D Perlin-Worley smoke noise volume...")
    p4 = tileable_value_noise_3d(size, 4, seed=101)
    p8 = tileable_value_noise_3d(size, 8, seed=102)
    p16 = tileable_value_noise_3d(size, 16, seed=103)
    perlin_fbm = 0.57 * p4 + 0.29 * p8 + 0.14 * p16

    w4 = tileable_worley_3d(size, 4, seed=201)
    w8 = tileable_worley_3d(size, 8, seed=202)
    w16 = tileable_worley_3d(size, 16, seed=203)

    # Channel R: Perlin-Worley cauliflower body (normalized)
    r_ch = 0.45 * perlin_fbm + 0.55 * (0.65 * w4 + 0.35 * w8)
    r_ch = (r_ch - r_ch.min()) / max(float(r_ch.max() - r_ch.min()), 1e-5)

    # Channel G: Mid-frequency Worley billow (crevices + lobes)
    g_ch = 0.70 * w8 + 0.30 * w16
    g_ch = (g_ch - g_ch.min()) / max(float(g_ch.max() - g_ch.min()), 1e-5)

    # Channel B: High-frequency Worley wisp/erode detail
    b_ch = w16
    b_ch = (b_ch - b_ch.min()) / max(float(b_ch.max() - b_ch.min()), 1e-5)

    # Channel A: Low-frequency smooth warp field
    a_ch = p4
    a_ch = (a_ch - a_ch.min()) / max(float(a_ch.max() - a_ch.min()), 1e-5)

    rgba = np.stack([r_ch, g_ch, b_ch, a_ch], axis=-1)
    rgba_u8 = np.clip(np.round(rgba * 255.0), 0, 255).astype(np.uint8)

    raw_path = os.path.join(out_dir, "smoke_noise_3d.raw")
    rgba_u8.tofile(raw_path)
    print(f"Wrote {raw_path} ({os.path.getsize(raw_path)} bytes)")

    print("Generating 64x64 tileable blue noise texture...")
    bn = generate_blue_noise_2d(64, seed=20261222)
    bn_rgba = np.stack([bn, bn, bn, np.full_like(bn, 255)], axis=-1)
    bn_path = os.path.join(out_dir, "blue_noise_64.png")
    Image.fromarray(bn_rgba, mode="RGBA").save(bn_path)
    print(f"Wrote {bn_path} ({os.path.getsize(bn_path)} bytes)")


if __name__ == "__main__":
    main()
