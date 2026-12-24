export type QualityName = 'low' | 'medium' | 'high' | 'ultra';

/** Every knob that trades image quality for frame time, in one table so presets stay comparable. */
export interface Quality {
  pixelRatio: number;
  shadowSize: number;
  shadowRange: number;
  treeNear: number;
  treeMid: number;
  undergrowth: number;
  grassCount: number;
  grassRange: number;
  textureSize: 512 | 1024;
  post: boolean;
  ambientOcclusion: boolean;
  bloom: boolean;
  rain: number;
  anisotropy: number;
  characterLod: number;
  environmentMap: boolean;
}

export const QUALITY: Record<QualityName, Quality> = {
  low: { pixelRatio: 0.75, shadowSize: 1024, shadowRange: 38, treeNear: 16, treeMid: 58, undergrowth: 34, grassCount: 5000, grassRange: 18, textureSize: 512, post: false, ambientOcclusion: false, bloom: false, rain: 1600, anisotropy: 2, characterLod: 9, environmentMap: false },
  medium: { pixelRatio: 1, shadowSize: 2048, shadowRange: 60, treeNear: 28, treeMid: 95, undergrowth: 55, grassCount: 16000, grassRange: 28, textureSize: 1024, post: true, ambientOcclusion: false, bloom: true, rain: 3500, anisotropy: 4, characterLod: 18, environmentMap: true },
  high: { pixelRatio: 1.25, shadowSize: 3072, shadowRange: 85, treeNear: 45, treeMid: 150, undergrowth: 85, grassCount: 42000, grassRange: 42, textureSize: 1024, post: true, ambientOcclusion: true, bloom: true, rain: 7000, anisotropy: 8, characterLod: 32, environmentMap: true },
  ultra: { pixelRatio: 2, shadowSize: 4096, shadowRange: 120, treeNear: 70, treeMid: 230, undergrowth: 120, grassCount: 90000, grassRange: 60, textureSize: 1024, post: true, ambientOcclusion: true, bloom: true, rain: 12000, anisotropy: 16, characterLod: 60, environmentMap: true },
};

/** A starting preset from the graphics adapter's name. Resolution scaling absorbs whatever this gets wrong. */
export function recommendQuality(): QualityName {
  const gl = document.createElement('canvas').getContext('webgl2'), info = gl?.getExtension('WEBGL_debug_renderer_info');
  const name = info ? String(gl!.getParameter(info.UNMASKED_RENDERER_WEBGL)) : '';
  gl?.getExtension('WEBGL_lose_context')?.loseContext();
  return gl ? qualityFor(name) : 'low';
}

export function qualityFor(name: string): QualityName {
  if (/swiftshader|llvmpipe|basic render|\bhd graphics/i.test(name)) return 'low';
  if (/rtx (40[789]|50[789])|rx (79|90)|m[2-9] (max|ultra)/i.test(name)) return 'ultra';
  if (/rtx|rx [67]\d{3}|gtx 1[06][678]|arc|apple m/i.test(name)) return 'high';
  return 'medium';
}
