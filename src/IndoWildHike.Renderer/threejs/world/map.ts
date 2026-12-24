import type { WorldData } from './worldData';

/** Seven indigo steps, valley to summit: the gradation of a Mega Mendung cloud, used as elevation tint. */
const BANDS = ['#101d3f', '#16264a', '#1f3767', '#2b4d86', '#3e6fa3', '#6f9abf', '#a5c1d2'].map((hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)));
const CONTOUR = 20;

/** Paint the valley as a contour map. Everything that can change is drawn over this by the interface. */
export function drawMap(canvas: HTMLCanvasElement, world: WorldData): void {
  const size = canvas.width, context = canvas.getContext('2d')!, image = context.createImageData(size, size), step = world.size / size;
  const heights = new Float32Array((size + 1) * (size + 1));
  for (let z = 0; z <= size; z++) for (let x = 0; x <= size; x++) {
    heights[z * (size + 1) + x] = world.height(Math.min(x * step, world.size - 1) - world.size / 2, Math.min(z * step, world.size - 1) - world.size / 2);
  }
  // Equal areas per band: most of the valley lies low, and equal heights would paint it one flat blue.
  const sorted = heights.filter((_, i) => i % 97 === 0).sort(), steps = BANDS.map((_, i) => sorted[Math.floor((i / BANDS.length) * sorted.length)]);
  for (let z = 0; z < size; z++) for (let x = 0; x < size; x++) {
    const i = z * (size + 1) + x, h = heights[i], right = heights[i + 1], down = heights[i + size + 1];
    let level = BANDS.length - 1;
    while (level > 0 && h < steps[level]) level--;
    const crosses = (interval: number) => Math.floor(h / interval) !== Math.floor(right / interval) || Math.floor(h / interval) !== Math.floor(down / interval);
    const line = crosses(CONTOUR * 5) ? 44 : crosses(CONTOUR) ? 18 : 0;
    // A little north-west light keeps ridges legible.
    const light = Math.max(-16, Math.min(16, (h - right + h - down) * 1.6));
    const o = (z * size + x) * 4;
    for (let c = 0; c < 3; c++) image.data[o + c] = BANDS[level][c] + line + light;
    image.data[o + 3] = 255;
  }
  context.putImageData(image, 0, 0);

  const at = (v: number) => (v / world.size + 0.5) * size;
  context.strokeStyle = context.fillStyle = '#c9d8de';
  context.lineCap = context.lineJoin = 'round';
  const { river } = world;
  for (let i = 1; i < river.length; i++) {
    context.lineWidth = Math.max(1.5, river[i].width / step / 1.6);
    context.beginPath();
    context.moveTo(at(river[i - 1].x), at(river[i - 1].z));
    context.lineTo(at(river[i].x), at(river[i].z));
    context.stroke();
  }
  const { lake } = world.region;
  context.beginPath();
  for (let a = 0; a < 90; a++) {
    // Follow the real shoreline: march outward until the bed rises above the water.
    const angle = (a / 90) * Math.PI * 2;
    let r = 4;
    while (r < lake.radius * 1.5 && world.height(lake.x + Math.cos(angle) * r, lake.z + Math.sin(angle) * r) < lake.level) r += 3;
    context.lineTo(at(lake.x + Math.cos(angle) * r), at(lake.z + Math.sin(angle) * r));
  }
  context.closePath();
  context.fill();
}
