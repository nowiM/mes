import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';
import { EffectComposer } from 'three/examples/jsm/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/examples/jsm/postprocessing/RenderPass.js';
import { GTAOPass } from 'three/examples/jsm/postprocessing/GTAOPass.js';
import { OutputPass } from 'three/examples/jsm/postprocessing/OutputPass.js';
import type { Theme } from '../lib/theme';

export type PressState = 'running' | 'stopped' | 'down';
export type PlantView = 'monitor' | 'login';

export interface PlantInput {
  theme: Theme;
  state: PressState;
  /** Production attainment 0..1. The press fills with blue from the floor up to this level. */
  progress: number;
  /** Strokes per minute reported by the PLC. */
  spm: number;
}

export interface Plant {
  update(input: PlantInput): void;
  dispose(): void;
}

interface PlantOptions {
  view: PlantView;
  /** Called on resize with the point on the press where the data panel's leader line starts (CSS px). */
  onAnchor?: (x: number, y: number) => void;
}

const LOOK = {
  light: {
    // sky must equal --scene in styles.css so the model fades into the page
    sky: 0xe8edf6, clay: 0xffffff, press: 0xffffff, ground: 0xf1f4fa, road: 0xdfe6f2, glass: 0xc3d3f2, metal: 0xe3e9f4,
    glassGlow: 0, hemiSky: 0xf4f7ff, hemiGround: 0xc4d5fb, hemi: 2.5, sun: 0xfffaf2, sunPower: 1.25,
    fill: 0x1f5bff, fillTop: 0x62adff, idle: 0x8fa0c0, idleTop: 0xb4c1da, fillGlow: 0.12, ao: 1,
  },
  dark: {
    sky: 0x0f1829, clay: 0x3f5177, press: 0x7387b3, ground: 0x1c2942, road: 0x152036, glass: 0x7fa6ff, metal: 0x5a6e98,
    glassGlow: 0.45, hemiSky: 0x8fa9dd, hemiGround: 0x0c1424, hemi: 1.35, sun: 0xb9ccff, sunPower: 1.5,
    fill: 0x2f6bff, fillTop: 0x58a6ff, idle: 0xb3c1e0, idleTop: 0xa3b4da, fillGlow: 0.7, ao: 0.9,
  },
} as const;

const LAMP = { running: 0x1fae6a, stopped: 0xf0a020, down: 0xe5484d } as const;

const PRESS_HEIGHT = 11.2;
const PITCH = 4.6;
const FRAME_MS = 1000 / 30;
/** Above this the slide would only flicker, so faster SPM values are drawn at this speed. */
const MAX_DRAWN_SPM = 72;

/** Deterministic random numbers: the plant looks the same on every visit. */
function seeded(seed: number) {
  let s = seed;
  return () => {
    s = (s * 16807) % 2147483647;
    return s / 2147483647;
  };
}

export function createPlant(canvas: HTMLCanvasElement, options: PlantOptions): Plant {
  const renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance' });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 1.5));
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.VSMShadowMap;

  const scene = new THREE.Scene();
  const background = new THREE.Color();
  scene.background = background;
  const fog = new THREE.Fog(0xffffff, 1, 2);
  scene.fog = fog;

  const clay = new THREE.MeshStandardMaterial({ roughness: 0.92 });
  const partClay = new THREE.MeshStandardMaterial({ roughness: 0.7 }); // blanks and door panels
  const ground = new THREE.MeshStandardMaterial({ roughness: 1 });
  const road = new THREE.MeshStandardMaterial({ roughness: 1 });
  const metal = new THREE.MeshStandardMaterial({ roughness: 0.6 });
  const glass = new THREE.MeshStandardMaterial({ roughness: 0.5 });
  const lamps = {
    down: new THREE.MeshStandardMaterial({ roughness: 0.4 }),
    stopped: new THREE.MeshStandardMaterial({ roughness: 0.4 }),
    running: new THREE.MeshStandardMaterial({ roughness: 0.4 }),
  };

  // The press body: clay that is tinted from the floor up to uLevel (world height).
  const uLevel = { value: 0 };
  const uFill = { value: new THREE.Color() };
  const uFillTop = { value: new THREE.Color() };
  const uGlow = { value: 0 };
  const pressClay = new THREE.MeshStandardMaterial({ roughness: 0.8 });
  pressClay.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, { uLevel, uFill, uFillTop, uGlow });
    shader.vertexShader = shader.vertexShader
      .replace('#include <common>', '#include <common>\nvarying float vHeight;')
      .replace('#include <begin_vertex>', '#include <begin_vertex>\nvHeight = (modelMatrix * vec4(position, 1.0)).y;');
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', '#include <common>\nvarying float vHeight;\nuniform float uLevel;\nuniform vec3 uFill;\nuniform vec3 uFillTop;\nuniform float uGlow;')
      .replace(
        '#include <color_fragment>',
        `#include <color_fragment>
        float below = 1.0 - smoothstep(uLevel - 0.25, uLevel + 0.25, vHeight);
        float depth = clamp(vHeight / max(uLevel, 0.6), 0.0, 1.0);
        float tint = below * mix(0.96, 0.6, depth);
        vec3 fillColor = mix(uFill, uFillTop, depth);
        diffuseColor.rgb = mix(diffuseColor.rgb, fillColor, tint);`,
      )
      .replace('#include <emissivemap_fragment>', '#include <emissivemap_fragment>\ntotalEmissiveRadiance += fillColor * tint * uGlow;');
  };

  const geometries: THREE.BufferGeometry[] = [];
  function geo<T extends THREE.BufferGeometry>(g: T): T {
    geometries.push(g);
    return g;
  }

  function put(parent: THREE.Object3D, g: THREE.BufferGeometry, m: THREE.Material, x: number, y: number, z: number) {
    const mesh = new THREE.Mesh(g, m);
    mesh.position.set(x, y, z);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    parent.add(mesh);
    return mesh;
  }

  /** Box standing on height y, centred on x/z. */
  function box(parent: THREE.Object3D, m: THREE.Material, w: number, h: number, d: number, x: number, y: number, z: number, r = 0.08) {
    const g = r > 0 ? new RoundedBoxGeometry(w, h, d, 2, Math.min(r, w / 2.1, h / 2.1, d / 2.1)) : new THREE.BoxGeometry(w, h, d);
    return put(parent, geo(g), m, x, y + h / 2, z);
  }

  function cylinder(parent: THREE.Object3D, m: THREE.Material, r: number, h: number, x: number, y: number, z: number, top = r) {
    return put(parent, geo(new THREE.CylinderGeometry(top, r, h, 40)), m, x, y + h / 2, z);
  }

  // --- Press -------------------------------------------------------------------------------
  const press = new THREE.Group();
  scene.add(press);
  box(press, pressClay, 7.6, 0.5, 6, 0, 0, 0, 0.1); // foundation frame
  box(press, pressClay, 6.8, 1.7, 5.2, 0, 0.5, 0, 0.14); // bed
  box(press, metal, 4.7, 0.3, 4.4, 0, 2.2, 0, 0.05); // bolster
  for (const x of [-2.75, 2.75]) {
    for (const z of [-1.95, 1.95]) {
      box(press, pressClay, 1.3, 5.4, 1.3, x, 2.2, z, 0.12); // upright
      cylinder(press, metal, 0.24, 0.42, x, 10.35, z); // tie-rod nut
      cylinder(press, metal, 0.4, 0.12, x, 10.3, z);
    }
  }
  box(press, pressClay, 7.1, 2.7, 5.4, 0, 7.6, 0, 0.22); // crown
  box(press, pressClay, 5.6, 0.16, 4, 0, 10.24, 0, 0.06); // crown deck
  box(press, metal, 1.7, 0.75, 1.3, -0.7, 10.4, -0.7, 0.1); // main motor
  box(press, metal, 1, 0.5, 1, 1.1, 10.4, 0.7, 0.08);
  for (let i = -2; i <= 2; i++) box(press, metal, 0.7, 0.1, 0.06, i * 1.05, 8.2, 2.71, 0); // crown vents
  // flywheel on the crown's +x face
  const flywheel = new THREE.Group();
  flywheel.position.set(3.72, 8.95, 0);
  flywheel.rotation.z = Math.PI / 2;
  press.add(flywheel);
  cylinder(flywheel, pressClay, 1.18, 0.42, 0, -0.21, 0);
  cylinder(flywheel, metal, 0.34, 0.62, 0, -0.31, 0);
  for (let i = 0; i < 5; i++) {
    const a = (i / 5) * Math.PI * 2;
    cylinder(flywheel, metal, 0.15, 0.5, Math.cos(a) * 0.74, -0.25, Math.sin(a) * 0.74);
  }
  // lower die, and the slide carrying the upper die
  box(press, metal, 3.5, 0.55, 2.9, 0, 2.5, 0, 0.06);
  const slide = new THREE.Group();
  press.add(slide);
  box(slide, pressClay, 4.1, 2.2, 3.6, 0, 0.6, 0, 0.12);
  box(slide, metal, 3.5, 0.6, 2.9, 0, 0, 0, 0.06);
  const SLIDE_LOW = 3.12;
  const SLIDE_STROKE = 1.75;
  // signal tower: red, amber, green from the top
  cylinder(press, metal, 0.07, 0.6, 2.9, 10.3, 0);
  cylinder(press, lamps.running, 0.2, 0.36, 2.9, 10.9, 0);
  cylinder(press, lamps.stopped, 0.2, 0.36, 2.9, 11.28, 0);
  cylinder(press, lamps.down, 0.2, 0.36, 2.9, 11.66, 0);
  // operator console
  box(press, metal, 0.5, 1.3, 0.4, 3.1, 0.12, 4.1, 0.05);
  box(press, glass, 0.62, 0.45, 0.12, 3.1, 1.4, 4.1, 0.04);

  // --- Line: destacker, conveyors, blanks and door panels ----------------------------------
  const line = new THREE.Group();
  scene.add(line);
  const BELT = 2.55;
  for (const side of [-1, 1]) {
    box(line, metal, 9.6, 0.22, 2.7, side * 8.4, BELT - 0.24, 0, 0.05);
    for (let i = 0; i < 4; i++) {
      for (const z of [-1.1, 1.1]) box(line, clay, 0.22, BELT - 0.3, 0.22, side * (4.6 + i * 2.4), 0.1, z, 0.03);
    }
    box(line, clay, 3.2, 3.6, 4.2, side * 14, 0.1, 0, 0.16); // destacker / inspection booth
    box(line, clay, 2.4, 0.25, 3.4, side * 14, 3.7, 0, 0.08);
    box(line, glass, 1.8, 0.9, 0.06, side * 14, 2.1, 2.1, 0);
  }

  const blankShape = roundedRect(3.3, 2.1, 0.1);
  const doorShape = roundedRect(3.1, 1.95, 0.28);
  // window opening and the service holes of a door inner panel
  const windowHole = new THREE.Path();
  windowHole.moveTo(-1.25, 0.12);
  windowHole.lineTo(1.2, 0.12);
  windowHole.lineTo(0.92, 0.78);
  windowHole.lineTo(-0.5, 0.78);
  windowHole.closePath();
  doorShape.holes.push(windowHole);
  for (const [x, y, r] of [[-0.75, -0.42, 0.26], [0.35, -0.42, 0.34], [1.08, -0.35, 0.14]] as const) {
    const hole = new THREE.Path();
    hole.absarc(x, y, r, 0, Math.PI * 2, true);
    doorShape.holes.push(hole);
  }
  const lying = (shape: THREE.Shape, depth: number) =>
    geo(new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: false, curveSegments: 16 }).rotateX(-Math.PI / 2));
  const blankGeo = lying(blankShape, 0.05);
  const doorGeo = lying(doorShape, 0.16);
  const parts: { mesh: THREE.Mesh; base: number }[] = [];
  for (let i = 1; i <= 3; i++) parts.push({ mesh: put(line, blankGeo, partClay, 0, BELT, 0), base: -PITCH * i });
  for (let i = 0; i < 3; i++) parts.push({ mesh: put(line, doorGeo, partClay, 0, BELT, 0), base: PITCH * i });

  // --- Press hall, cut open towards the viewer ----------------------------------------------
  const hall = new THREE.Group();
  scene.add(hall);
  const HW = 36;
  const HD = 21;
  box(hall, clay, HW + 2, 0.7, HD + 2, 0, -0.7, 0, 0.12);
  box(hall, ground, HW, 0.06, HD, 0, 0, 0, 0);
  const wallH = 6.4;
  box(hall, clay, HW, wallH, 0.4, 0, 0, -HD / 2, 0.05);
  box(hall, clay, 0.4, wallH, HD, -HW / 2, 0, 0, 0.05);
  box(hall, clay, HW, 0.7, 0.4, 0, 0, HD / 2, 0.05);
  box(hall, clay, 0.4, 0.7, HD, HW / 2, 0, 0, 0.05);
  for (let i = 0; i <= 6; i++) {
    const x = -HW / 2 + (i * HW) / 6;
    box(hall, clay, 0.6, wallH + 0.5, 0.7, x, 0, -HD / 2 + 0.3, 0.05);
    box(hall, clay, 0.6, 1.1, 0.7, x, 0, HD / 2, 0.05);
    if (i < 6) box(hall, glass, 4.2, 1.3, 0.1, x + 3, 3.9, -HD / 2 + 0.22, 0);
  }
  for (let i = 1; i < 4; i++) {
    const z = -HD / 2 + (i * HD) / 4;
    box(hall, clay, 0.7, wallH + 0.5, 0.6, -HW / 2 + 0.3, 0, z, 0.05);
    box(hall, clay, 0.7, 1.1, 0.6, HW / 2, 0, z, 0.05);
  }
  for (let i = 0; i < 4; i++) box(hall, glass, 0.1, 1.3, 3.4, -HW / 2 + 0.22, 3.9, -HD / 2 + 2.65 + i * 5.25, 0);
  // stacked blanks and part racks
  for (const [x, z, n] of [[-12, 6.8, 5], [-8.4, 6.8, 3], [10.4, 6.8, 4], [14, 6.8, 6], [-12, -7.4, 4], [12, -7.4, 5]] as const) {
    box(hall, metal, 2.7, 0.2, 2, x, 0.06, z, 0.03);
    for (let i = 0; i < n; i++) box(hall, clay, 2.4, 0.22, 1.7, x, 0.3 + i * 0.27, z, 0.03);
  }

  // --- Site around the hall ------------------------------------------------------------------
  const site = new THREE.Group();
  site.position.y = -0.7;
  scene.add(site);
  const field = put(site, geo(new THREE.PlaneGeometry(500, 500).rotateX(-Math.PI / 2)), ground, 0, 0, 0);
  field.castShadow = false;

  const strip = (w: number, d: number, x: number, z: number) => {
    const mesh = put(site, geo(new THREE.PlaneGeometry(w, d).rotateX(-Math.PI / 2)), road, x, 0.03, z);
    mesh.castShadow = false;
  };
  strip(260, 5, 0, 17);
  strip(260, 5, 0, -42);
  strip(5, 260, 26, 0);
  strip(5, 260, -46, 0);

  // sawtooth-roof body shop behind the press hall
  const TOOTH = 4.4;
  const saw = new THREE.Shape();
  saw.moveTo(0, 0);
  for (let i = 0; i < 7; i++) {
    saw.lineTo(i * TOOTH, 5.6);
    saw.lineTo(i * TOOTH, 7.6);
    saw.lineTo((i + 1) * TOOTH, 5.6);
  }
  saw.lineTo(7 * TOOTH, 0);
  saw.closePath();
  put(site, geo(new THREE.ExtrudeGeometry(saw, { depth: 17, bevelEnabled: false })), clay, -14, 0, -36);
  for (let i = 0; i < 7; i++) box(site, glass, 0.06, 1.3, 15.6, -14.02 + i * TOOTH, 6, -27.5, 0);
  for (let i = 0; i < 6; i++) box(site, glass, 3.2, 1.4, 0.08, -11 + i * 4.9, 2.4, -19, 0);

  // cooling towers
  const towerProfile = [[3.5, 0], [2.85, 2.2], [2.3, 5], [2.05, 7.6], [2.15, 9.6], [2.36, 10.9], [2.32, 11], [2.02, 11], [1.96, 10.9], [1.85, 9.4], [1.8, 7.6]];
  const tower = geo(new THREE.LatheGeometry(towerProfile.map(([r, y]) => new THREE.Vector2(r, y)), 56));
  for (const [x, z] of [[-29, -14], [-29, -23]]) put(site, tower, clay, x, 0, z);
  for (const [x, z] of [[-29, -14], [-29, -23]]) put(site, geo(new THREE.CylinderGeometry(1.8, 1.8, 0.1, 40)), metal, x, 7.8, z);

  // ribbed storage tanks
  for (const [x, z, r, h] of [[-29, 0, 4, 6], [-29, 9.6, 3.4, 4.6], [-37.5, 3, 3.2, 7.4]]) {
    cylinder(site, clay, r, h, x, 0, z);
    cylinder(site, clay, r * 0.97, 0.3, x, h, z, r * 0.7);
    cylinder(site, metal, r * 0.3, 0.3, x, h + 0.25, z);
    const rib = geo(new THREE.BoxGeometry(0.14, h, 0.14));
    for (let i = 0; i < 28; i++) {
      const a = (i / 28) * Math.PI * 2;
      put(site, rib, clay, x + Math.cos(a) * r, h / 2, z + Math.sin(a) * r);
    }
  }

  // office block with window bands
  box(site, clay, 9, 10, 12, 35.5, 0, -27, 0.12);
  box(site, clay, 6, 1.2, 7, 35.5, 10, -27, 0.1);
  for (let f = 0; f < 4; f++) {
    box(site, glass, 7.8, 1, 0.08, 35.5, 1.6 + f * 2.2, -20.98, 0);
    box(site, glass, 0.08, 1, 10.6, 40.02, 1.6 + f * 2.2, -27, 0);
  }

  // surrounding low halls, kept clear of the hand-placed site and the roads
  const random = seeded(42);
  const blocks: THREE.Matrix4[] = [];
  const keepOut = (x: number, z: number, w: number, d: number) =>
    (x + w / 2 > -43 && x - w / 2 < 42 && z + d / 2 > -39 && z - d / 2 < 13.8) ||
    Math.abs(z - 17) < d / 2 + 3.4 || Math.abs(z + 42) < d / 2 + 3.4 || Math.abs(x - 26) < w / 2 + 3.4 || Math.abs(x + 46) < w / 2 + 3.4;
  for (let gx = -120; gx <= 90; gx += 13) {
    for (let gz = -120; gz <= 90; gz += 11) {
      const w = 6 + random() * 5.5;
      const d = 5 + random() * 4.5;
      const h = 1.8 + random() * random() * 8;
      const x = gx + random() * 2;
      const z = gz + random() * 2;
      if (keepOut(x, z, w, d)) continue;
      blocks.push(new THREE.Matrix4().compose(new THREE.Vector3(x, h / 2, z), new THREE.Quaternion(), new THREE.Vector3(w, h, d)));
      if (random() > 0.35) {
        const rw = w * (0.2 + random() * 0.35);
        const rd = d * (0.2 + random() * 0.35);
        blocks.push(
          new THREE.Matrix4().compose(
            new THREE.Vector3(x + (random() - 0.5) * (w - rw) * 0.8, h + 0.3, z + (random() - 0.5) * (d - rd) * 0.8),
            new THREE.Quaternion(),
            new THREE.Vector3(rw, 0.6, rd),
          ),
        );
      }
    }
  }
  instances(geo(new THREE.BoxGeometry(1, 1, 1)), clay, blocks);

  // trees along the roads
  const crowns: THREE.Matrix4[] = [];
  const trunks: THREE.Matrix4[] = [];
  const tree = (x: number, z: number) => {
    const s = 0.75 + random() * 0.5;
    crowns.push(new THREE.Matrix4().compose(new THREE.Vector3(x, 1.5 * s, z), new THREE.Quaternion(), new THREE.Vector3(s * 0.75, s * 0.95, s * 0.75)));
    trunks.push(new THREE.Matrix4().compose(new THREE.Vector3(x, 0.4 * s, z), new THREE.Quaternion(), new THREE.Vector3(s, s, s)));
  };
  for (let i = -42; i < 80; i += 3.1) if (Math.abs(i - 26) > 4) tree(i, 13.3);
  for (let i = -38; i < 80; i += 3.1) if (Math.abs(i - 17) > 4 && Math.abs(i + 42) > 4) tree(22.4, i);
  instances(geo(new THREE.IcosahedronGeometry(1, 2)), clay, crowns);
  instances(geo(new THREE.CylinderGeometry(0.09, 0.09, 1, 8)), clay, trunks);

  // trucks at the kerb
  for (const [x, z, turn] of [[4, 18.2, 0], [-16, 15.9, Math.PI], [27.2, -6, Math.PI / 2]] as const) {
    const truck = new THREE.Group();
    truck.position.set(x, 0.05, z);
    truck.rotation.y = turn;
    site.add(truck);
    box(truck, clay, 4.4, 1.7, 1.6, 0, 0.45, 0, 0.06);
    box(truck, clay, 1.1, 1.3, 1.5, 2.95, 0.35, 0, 0.12);
    box(truck, glass, 0.06, 0.5, 1.2, 3.5, 1, 0, 0);
    for (const wx of [-1.5, -0.8, 2.9]) for (const wz of [-0.7, 0.7]) cylinder(truck, metal, 0.32, 0.2, wx, 0.2, wz).rotation.x = Math.PI / 2;
  }

  function instances(g: THREE.BufferGeometry, m: THREE.Material, list: THREE.Matrix4[]) {
    const mesh = new THREE.InstancedMesh(g, m, list.length);
    list.forEach((matrix, i) => mesh.setMatrixAt(i, matrix));
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    mesh.frustumCulled = false;
    site.add(mesh);
  }

  // --- Light and camera -------------------------------------------------------------------------
  const hemi = new THREE.HemisphereLight();
  scene.add(hemi);
  const sun = new THREE.DirectionalLight();
  sun.position.set(-34, 62, 18);
  sun.castShadow = true;
  sun.shadow.mapSize.set(2048, 2048);
  Object.assign(sun.shadow.camera, { left: -62, right: 62, top: 62, bottom: -62, near: 1, far: 190 });
  sun.shadow.radius = 5;
  sun.shadow.blurSamples = 16;
  sun.shadow.bias = -0.0004;
  scene.add(sun);

  const login = options.view === 'login';
  const camera = new THREE.PerspectiveCamera(login ? 26 : 20, 1, 10, 400);
  const direction = (login ? new THREE.Vector3(0.95, 0.5, 1.25) : new THREE.Vector3(0.82, 0.78, 1.2)).normalize();
  const target = new THREE.Vector3(0, login ? 5 : 3.6, 0);

  const composer = new EffectComposer(renderer, new THREE.WebGLRenderTarget(1, 1, { samples: 4, type: THREE.HalfFloatType }));
  composer.addPass(new RenderPass(scene, camera));
  const ao = new GTAOPass(scene, camera, 1, 1);
  ao.updateGtaoMaterial({ radius: 1.5, distanceExponent: 1.3, thickness: 0.8, scale: 1.05, samples: 20 });
  ao.updatePdMaterial({ lumaPhi: 10, depthPhi: 2, normalPhi: 3, radius: 10, radiusExponent: 1.5, rings: 2, samples: 16 });
  // Fade the occlusion out with the fog, otherwise distant buildings keep dark outlines.
  const aoFade = { value: new THREE.Vector2(1, 2) };
  ao.gtaoMaterial.uniforms.aoFade = aoFade;
  ao.gtaoMaterial.fragmentShader = ao.gtaoMaterial.fragmentShader
    .replace('void main()', 'uniform vec2 aoFade;\nvoid main()')
    .replace('ao = pow(ao, scale);', 'ao = pow(max(ao, 0.0), scale);\nao = mix(ao, 1.0, smoothstep(aoFade.x, aoFade.y, -viewPos.z));');
  composer.addPass(ao);
  composer.addPass(new OutputPass());

  function resize() {
    const w = canvas.clientWidth;
    const h = canvas.clientHeight;
    if (w === 0 || h === 0) return;
    const aspect = w / h;
    camera.aspect = aspect;
    // world height visible at the press; narrow canvases zoom out to keep the press in frame
    const visible = login ? Math.max(19, 17 / aspect) : Math.max(32, 23 / aspect);
    const distance = visible / 2 / Math.tan(THREE.MathUtils.degToRad(camera.fov / 2));
    camera.position.copy(target).addScaledVector(direction, distance);
    camera.lookAt(target);
    // leave room beside the press: data panel on the right (monitor), form on the left (login)
    const shift = login || w <= 820 ? 0 : w * 0.13;
    camera.setViewOffset(w, h, shift, 0, w, h);
    camera.updateProjectionMatrix();
    camera.updateMatrixWorld();
    fog.near = distance * 1.12;
    fog.far = distance * 1.12 + (login ? 75 : 95);
    aoFade.value.set(distance * 1.05, distance * 1.05 + 45);
    renderer.setSize(w, h, false);
    composer.setPixelRatio(renderer.getPixelRatio());
    composer.setSize(w, h);
    const anchor = new THREE.Vector3(4.05, 8.95, 0).project(camera);
    options.onAnchor?.(((anchor.x + 1) / 2) * w, ((1 - anchor.y) / 2) * h);
    draw();
  }

  // --- Animation -------------------------------------------------------------------------------------
  const calm = window.matchMedia('(prefers-reduced-motion: reduce)');
  let input: PlantInput | null = null;
  let level = 0;
  let levelTarget = 0;
  let phase = 0; // 0..1 within one stroke; 0 = slide at the top
  let speed = 0; // strokes per second, eased so the press winds down instead of freezing
  let frame = 0;
  let last = 0;
  let probes = 0;
  let fastest = Infinity;
  let dirty = true;

  function pose() {
    slide.position.y = SLIDE_LOW + (SLIDE_STROKE * (1 + Math.cos(phase * Math.PI * 2))) / 2;
    flywheel.rotation.x = -phase * Math.PI * 2;
    // parts advance one pitch while the dies are open (around the top of the stroke)
    const open = (phase + 0.28) % 1;
    const move = THREE.MathUtils.smoothstep(open, 0, 0.56);
    for (const p of parts) p.mesh.position.x = p.base + move * PITCH;
    uLevel.value = level;
  }

  function draw() {
    pose();
    composer.render();
  }

  function loop(now: number) {
    frame = requestAnimationFrame(loop);
    const elapsed = now - last;
    if (elapsed < FRAME_MS - 2) return;
    last = now;
    const dt = Math.min(elapsed, 100) / 1000;
    const wanted = input?.state === 'running' && !calm.matches ? Math.min(input.spm, MAX_DRAWN_SPM) / 60 : 0;
    const moving = wanted > 0 || speed > 0.01 || Math.abs(levelTarget - level) > 0.005;
    if (!moving && !dirty) return;
    speed = wanted === 0 && speed <= 0.01 ? 0 : speed + (wanted - speed) * Math.min(1, dt * 2.5);
    phase = (phase + speed * dt) % 1;
    level = calm.matches ? levelTarget : level + (levelTarget - level) * Math.min(1, dt * 2.2);
    dirty = false;
    draw();
    if (ao.enabled && probes < 8) probeGpu();
  }

  /** Weak GPU: ambient occlusion is the most expensive pass, so drop it when a frame takes too long to render. */
  function probeGpu() {
    const gl = renderer.getContext();
    const waitForGpu = () => gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4));
    waitForGpu();
    const start = performance.now();
    composer.render();
    waitForGpu();
    // The fastest frame counts: single frames are slow while shaders compile or the GPU leaves power saving.
    fastest = Math.min(fastest, performance.now() - start);
    probes += 1;
    if (probes === 8 && fastest > FRAME_MS) ao.enabled = false;
  }

  function update(next: PlantInput) {
    input = next;
    const look = LOOK[next.theme];
    background.setHex(look.sky);
    fog.color.setHex(look.sky);
    clay.color.setHex(look.clay);
    pressClay.color.setHex(look.press);
    partClay.color.setHex(look.press);
    ground.color.setHex(look.ground);
    road.color.setHex(look.road);
    metal.color.setHex(look.metal);
    glass.color.setHex(look.glass);
    glass.emissive.setHex(look.glass);
    glass.emissiveIntensity = look.glassGlow;
    hemi.color.setHex(look.hemiSky);
    hemi.groundColor.setHex(look.hemiGround);
    hemi.intensity = look.hemi;
    sun.color.setHex(look.sun);
    sun.intensity = look.sunPower;
    ao.blendIntensity = look.ao;
    uFill.value.setHex(next.state === 'running' ? look.fill : look.idle);
    uFillTop.value.setHex(next.state === 'running' ? look.fillTop : look.idleTop);
    uGlow.value = next.state === 'running' ? look.fillGlow : 0;
    for (const key of ['running', 'stopped', 'down'] as const) {
      const lit = key === next.state;
      lamps[key].color.setHex(lit ? LAMP[key] : look.metal);
      lamps[key].emissive.setHex(LAMP[key]);
      lamps[key].emissiveIntensity = lit ? 0.7 : 0;
    }
    levelTarget = THREE.MathUtils.clamp(next.progress, 0, 1) * (PRESS_HEIGHT - 0.4);
    dirty = true;
  }

  const observer = new ResizeObserver(resize);
  observer.observe(canvas);
  frame = requestAnimationFrame(loop);

  return {
    update,
    dispose() {
      cancelAnimationFrame(frame);
      observer.disconnect();
      geometries.forEach((g) => g.dispose());
      [clay, partClay, ground, road, metal, glass, pressClay, ...Object.values(lamps)].forEach((m) => m.dispose());
      sun.shadow.dispose();
      ao.dispose();
      composer.dispose();
      renderer.dispose();
    },
  };
}

function roundedRect(w: number, h: number, r: number): THREE.Shape {
  const s = new THREE.Shape();
  const x = -w / 2;
  const y = -h / 2;
  s.moveTo(x + r, y);
  s.lineTo(x + w - r, y);
  s.quadraticCurveTo(x + w, y, x + w, y + r);
  s.lineTo(x + w, y + h - r);
  s.quadraticCurveTo(x + w, y + h, x + w - r, y + h);
  s.lineTo(x + r, y + h);
  s.quadraticCurveTo(x, y + h, x, y + h - r);
  s.lineTo(x, y + r);
  s.quadraticCurveTo(x, y, x + r, y);
  return s;
}
