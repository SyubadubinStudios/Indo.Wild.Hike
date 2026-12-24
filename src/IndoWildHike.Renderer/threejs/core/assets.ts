import * as THREE from 'three';
import { GLTFLoader, type GLTF } from 'three/addons/loaders/GLTFLoader.js';
import { MeshoptDecoder } from 'three/addons/libs/meshopt_decoder.module.js';

const BASE = new URL('../assets/', import.meta.url).href;
const gltf = new GLTFLoader().setMeshoptDecoder(MeshoptDecoder);
const models = new Map<string, Promise<GLTF>>();

export const assetUrl = (path: string) => BASE + path;

/** Load a model once; later calls share the same promise. */
export function loadModel(name: string): Promise<GLTF> {
  let model = models.get(name);
  if (!model) {
    model = gltf.loadAsync(`${BASE}models/${name}.glb`);
    models.set(name, model);
  }
  return model;
}

async function loadPixels(file: string, size: number): Promise<Uint8Array> {
  const response = await fetch(`${BASE}textures/${file}`);
  if (!response.ok) throw new Error(`Texture ${file}: HTTP ${response.status}`);
  const bitmap = await createImageBitmap(await response.blob(), { premultiplyAlpha: 'none', colorSpaceConversion: 'none', resizeWidth: size, resizeHeight: size, resizeQuality: 'high' });
  const canvas = new OffscreenCanvas(size, size);
  const context = canvas.getContext('2d', { willReadFrequently: true })!;
  context.drawImage(bitmap, 0, 0);
  bitmap.close();
  return new Uint8Array(context.getImageData(0, 0, size, size).data.buffer);
}

/** Pack equally sized images into one array texture, so terrain needs two samplers instead of ten. */
export async function loadTextureArray(files: string[], size: number, srgb: boolean, anisotropy: number): Promise<THREE.DataArrayTexture> {
  const data = new Uint8Array(size * size * 4 * files.length);
  const layers = await Promise.all(files.map((file) => loadPixels(file, size)));
  layers.forEach((pixels, i) => data.set(pixels, i * size * size * 4));
  const texture = new THREE.DataArrayTexture(data, size, size, files.length);
  texture.format = THREE.RGBAFormat;
  texture.colorSpace = srgb ? THREE.SRGBColorSpace : THREE.NoColorSpace;
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.minFilter = THREE.LinearMipmapLinearFilter;
  texture.magFilter = THREE.LinearFilter;
  texture.generateMipmaps = true;
  texture.anisotropy = anisotropy;
  texture.needsUpdate = true;
  return texture;
}

export async function loadTexture(file: string, srgb: boolean, anisotropy = 4): Promise<THREE.Texture> {
  const texture = await new THREE.TextureLoader().loadAsync(`${BASE}textures/${file}`);
  texture.colorSpace = srgb ? THREE.SRGBColorSpace : THREE.NoColorSpace;
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.flipY = false;
  texture.anisotropy = anisotropy;
  return texture;
}
