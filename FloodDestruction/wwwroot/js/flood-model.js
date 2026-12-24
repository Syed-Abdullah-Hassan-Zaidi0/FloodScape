// 3D model of a flood on the lower Indus. An illustration, not a simulation and not satellite data.
import * as THREE from "../lib/three/three.module.min.js";
import { OrbitControls } from "../lib/three/OrbitControls.js";

const W = 26, D = 15, BREACH = 2.6, LENGTH = 16; // block size, breach position along the river, seconds
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
const step = (a, b, v) => { const t = clamp((v - a) / (b - a)); return t * t * (3 - 2 * t); };
const bell = (v, w) => Math.exp(-(v * v) / (w * w));
const course = x => Math.sin(x * .33) * 1.3 - 1.4;
const noise = (x, z) => Math.sin(x * 1.7 + z * .6) * .5 + Math.sin(z * 2.3 - x * .9) * .3 + Math.sin(x * 4.1 + z * 3.3) * .2;
const mountain = x => step(-5.5, -12.5, x);

/** Ground height. The river bed lies on a ridge between two bunds; "broken" lowers one bund at the breach. */
function ground(x, z, broken) {
    const side = z - course(x), d = Math.abs(side), plain = 1 - mountain(x);
    let bund = .5 * bell(d - 1.45, .3);
    if (side > 0) bund *= 1 - .95 * broken * bell(x - BREACH, .9);
    const cut = side > 0 ? .55 * broken * bell(x - BREACH, .8) * bell(d - 1.5, .7) : 0;
    const peaks = mountain(x) * (2.7 + noise(x * .9, z * .9) * 1.5) * (1 - .92 * bell(d, 1.5));
    return plain * (.95 * bell(d, 2.5) + bund - cut + noise(x, z) * .035) - .62 * bell(d, .95) + peaks + mountain(x) * .75;
}

export function create(root) {
    const host = root.querySelector("[data-canvas]"), slider = root.querySelector("[data-time]");
    const button = root.querySelector("[data-play]"), stages = [...root.querySelectorAll("[data-stage]")];
    const reduced = matchMedia("(prefers-reduced-motion: reduce)").matches;
    let renderer;
    try { renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true }); }
    catch { root.classList.add("no-3d"); return { dispose() { } }; }

    renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFShadowMap;
    host.append(renderer.domElement);
    renderer.domElement.setAttribute("aria-hidden", "true");
    const scene = new THREE.Scene(), camera = new THREE.PerspectiveCamera(32, 1, .1, 120);
    const controls = new OrbitControls(camera, renderer.domElement);
    Object.assign(controls, { enableZoom: false, enablePan: false, enableDamping: true, minPolarAngle: .55, maxPolarAngle: 1.36 });
    renderer.domElement.style.touchAction = "pan-y"; // a vertical swipe still scrolls the page

    const sun = new THREE.DirectionalLight("#fff3da", 2.7);
    sun.position.set(-3, 15, 11);
    sun.castShadow = true;
    sun.shadow.mapSize.set(1024, 1024);
    Object.assign(sun.shadow.camera, { left: -15, right: 15, top: 12, bottom: -12, near: 1, far: 40 });
    sun.shadow.bias = -.002;
    sun.shadow.normalBias = .05;
    const sky = new THREE.HemisphereLight("#cfe2ff", "#7a5a3a", 1.7);
    scene.add(sun, sky);
    const owned = [];
    const own = item => (owned.push(item), item);
    const material = (color, options) => own(new THREE.MeshStandardMaterial({ color, roughness: .9, ...options }));

    // Land
    const land = own(new THREE.PlaneGeometry(W, D, 156, 90).rotateX(-Math.PI / 2));
    const at = land.attributes.position, tint = new Float32Array(at.count * 3), colour = new THREE.Color();
    const crops = ["#7fb551", "#95c25a", "#d9b64c", "#5f9f4a", "#b9cc62"];
    for (let i = 0; i < at.count; i++) {
        const x = at.getX(i), z = at.getZ(i), d = Math.abs(z - course(x)), m = mountain(x), y = ground(x, z, 0);
        const plot = Math.abs(Math.floor(x / 1.5) * 7 + Math.floor(z / 1.1) * 13) % crops.length;
        colour.set(m > .12 ? (y > 3.3 ? "#ffffff" : y > 1.9 ? "#8d7158" : "#a98a63") : d < 1.05 ? "#b79a6c" : d < 1.95 ? "#c69a5d" : crops[plot]);
        colour.toArray(tint, i * 3);
    }
    land.setAttribute("color", new THREE.BufferAttribute(tint, 3));
    const landMesh = new THREE.Mesh(land, material("#ffffff", { vertexColors: true, flatShading: true }));
    landMesh.receiveShadow = landMesh.castShadow = true;
    scene.add(landMesh);
    const shape = broken => { for (let i = 0; i < at.count; i++) at.setY(i, ground(at.getX(i), at.getZ(i), broken)); at.needsUpdate = true; land.computeVertexNormals(); };

    // Cut sides of the block
    const cut = [], base = -1.5, edge = (x1, z1, x2, z2) => {
        for (let i = 0; i < 120; i++) {
            const p = t => [x1 + (x2 - x1) * t, z1 + (z2 - z1) * t], [ax, az] = p(i / 120), [bx, bz] = p((i + 1) / 120);
            const ah = ground(ax, az, 0), bh = ground(bx, bz, 0);
            cut.push(ax, ah, az, ax, base, az, bx, bh, bz, bx, bh, bz, ax, base, az, bx, base, bz);
        }
    };
    edge(-W / 2, D / 2, W / 2, D / 2); edge(W / 2, D / 2, W / 2, -D / 2); edge(W / 2, -D / 2, -W / 2, -D / 2); edge(-W / 2, -D / 2, -W / 2, D / 2);
    const sides = own(new THREE.BufferGeometry());
    sides.setAttribute("position", new THREE.Float32BufferAttribute(cut, 3));
    sides.computeVertexNormals();
    scene.add(new THREE.Mesh(sides, material("#8a5f3a", { side: THREE.DoubleSide })));

    // Water: a ribbon in the river bed and a sheet that spreads from the breach
    const water = material("#2f86e8", { transparent: true, opacity: .88, roughness: .18, metalness: .1 });
    const river = own(new THREE.PlaneGeometry(W, 3, 130, 8).rotateX(-Math.PI / 2)), rp = river.attributes.position;
    const across = Float32Array.from({ length: rp.count }, (_, i) => rp.getZ(i));
    scene.add(new THREE.Mesh(river, water));
    const flood = own(new THREE.PlaneGeometry(W - 7, D, 110, 90).rotateX(-Math.PI / 2).translate(3.5, 0, 0)), fp = flood.attributes.position;
    const floodMesh = new THREE.Mesh(flood, water);
    scene.add(floodMesh);

    // Villages and trees stand on the low side
    const spots = (count, seed, ok) => {
        const list = []; let n = seed;
        const next = () => (n = (n * 16807) % 2147483647) / 2147483647;
        for (let tries = 0; list.length < count && tries < 4000; tries++) {
            const x = next() * (W - 9) - 4.2, z = next() * (D - 1) - D / 2 + .5;
            if (Math.abs(z - course(x)) > 2.9 && ok(x, z) && list.every(p => Math.hypot(p.x - x, p.z - z) > .72)) list.push({ x, z, turn: Math.floor(next() * 4) * Math.PI / 2 + next() * .3, size: .8 + next() * .5 });
        }
        return list;
    };
    const near = (x, z) => [[5.4, 3.6], [-1.2, 4.6], [9.8, 5], [4, -5.6]].some(([a, b]) => Math.hypot(a - x, b - z) < 1.9);
    const place = (geometry, look, list, lift, colours) => {
        const mesh = own(new THREE.InstancedMesh(own(geometry), look, list.length)), m = new THREE.Object3D();
        list.forEach((p, i) => {
            m.position.set(p.x, ground(p.x, p.z, 0) + lift * p.size, p.z); m.rotation.y = p.turn; m.scale.setScalar(p.size); m.updateMatrix();
            mesh.setMatrixAt(i, m.matrix);
            if (colours) mesh.setColorAt(i, colour.set(colours[i % colours.length]));
        });
        mesh.castShadow = mesh.receiveShadow = true;
        scene.add(mesh);
    };
    const homes = spots(38, 71, near), trees = spots(60, 933, (x, z) => !near(x, z));
    place(new THREE.BoxGeometry(.52, .4, .44), material("#fff8ea"), homes, .2);
    place(new THREE.ConeGeometry(.46, .28, 4).rotateY(Math.PI / 4), material("#ffffff"), homes, .53, ["#c23a50", "#f2a71b", "#1c3faa", "#c23a50"]);
    place(new THREE.CylinderGeometry(.04, .06, .4, 5), material("#6d4c2f"), trees, .2);
    place(new THREE.IcosahedronGeometry(.27, 0), material("#ffffff", { flatShading: true }), trees, .56, ["#3f8a4a", "#57a052", "#2f7a52"]);

    // Clouds and rain
    const cloudLook = material("#f4f7ff", { flatShading: true, transparent: true }), puff = own(new THREE.IcosahedronGeometry(1, 1)), clouds = new THREE.Group();
    [[-9, 6.1, -3], [-6, 6.5, 2.6], [-1, 6.3, -2.6], [4.4, 6.6, 1.2]].forEach(([x, y, z]) => {
        for (let i = 0; i < 5; i++) {
            const m = new THREE.Mesh(puff, cloudLook);
            m.position.set(x + (i - 2) * .85, y + Math.sin(i * 2.1) * .22, z + Math.cos(i * 1.7) * .5);
            m.scale.set(1, .55, .8).multiplyScalar(1.05 - Math.abs(i - 2) * .22);
            clouds.add(m);
        }
    });
    scene.add(clouds);
    const drops = 420, rain = own(new THREE.BufferGeometry()), seeds = Array.from({ length: drops }, (_, i) => ({ x: ((i * 7.31) % 18) - 12, z: ((i * 3.77) % 9) - 4.6, o: (i * .618) % 1 }));
    rain.setAttribute("position", new THREE.BufferAttribute(new Float32Array(drops * 6), 3));
    const rainLook = own(new THREE.LineBasicMaterial({ color: "#a9d4ff", transparent: true }));
    const rainMesh = new THREE.LineSegments(rain, rainLook);
    rainMesh.frustumCulled = false;
    scene.add(rainMesh);

    let time = reduced ? .62 : 0, playing = false, wasBroken = -1, frame = 0, last = 0, shown = false, touched = false;

    function draw(now) {
        const wet = step(0, .08, time) * (1 - step(.72, .86, time)), rise = step(.1, .42, time);
        const broken = step(.42, .52, time), spread = step(.47, .95, time) * 17, level = -.05 + step(.47, 1, time) * .4;
        if (broken !== wasBroken) { shape(broken); wasBroken = broken; }
        const s = now / 1000, high = .5 + rise * .78 - broken * .22;
        for (let i = 0; i < rp.count; i++) {
            const x = rp.getX(i), z = course(x) + across[i];
            rp.setZ(i, z);
            rp.setY(i, mountain(x) * .62 + high + Math.sin(x * 2.4 - s * 3.2) * .022 - step(1.25, 1.5, Math.abs(across[i])) * .5);
        }
        rp.needsUpdate = true; river.computeVertexNormals();
        floodMesh.visible = spread > .05;
        if (floodMesh.visible) {
            const mouth = course(BREACH) + 1.2;
            for (let i = 0; i < fp.count; i++) {
                const x = fp.getX(i), z = fp.getZ(i), side = z - course(x), r = Math.hypot((x - BREACH) * .9, z - mouth) + noise(x, z) * .5;
                const drop = high - level, chute = Math.max(0, bell(x - BREACH, .75)) * step(2.9, 1.2, side) * drop * broken;
                fp.setY(i, side < .9 || x < -5.6 ? -1.2 : level + chute + Math.sin(x * 3 + z * 2 - s * 2.2) * .014 - step(spread - 1.6, spread, r) * .9);
            }
            fp.needsUpdate = true; flood.computeVertexNormals();
        }
        clouds.position.x = Math.sin(s * .12) * .5;
        cloudLook.opacity = .35 + wet * .6;
        cloudLook.color.set("#f4f7ff").lerp(colour.set("#8f9fc4"), wet);
        rainLook.opacity = wet * .75; rainMesh.visible = wet > .02;
        sun.intensity = 2.7 - wet * 1.2;
        const p = rain.attributes.position;
        seeds.forEach((d, i) => { const y = 5.9 - ((s * 1.5 + d.o) % 1) * 6; p.setXYZ(i * 2, d.x, y, d.z); p.setXYZ(i * 2 + 1, d.x - .05, y + .34, d.z); });
        p.needsUpdate = true;
        renderer.render(scene, camera);
    }

    function show() {
        slider.value = String(Math.round(time * 100));
        const current = time < .14 ? 0 : time < .42 ? 1 : time < .6 ? 2 : 3;
        stages.forEach((node, i) => node.classList.toggle("on", i === current));
        slider.setAttribute("aria-valuetext", stages[current].textContent.trim());
        button.textContent = playing ? "Pause" : time >= 1 ? "Play again" : "Play";
    }
    function loop(now) {
        frame = requestAnimationFrame(loop);
        const dt = Math.min(.1, (now - last) / 1000); last = now;
        if (playing) {
            time = Math.min(1, time + dt / LENGTH);
            if (time >= 1) playing = false;
            show();
        }
        controls.autoRotate = !touched && !reduced; controls.autoRotateSpeed = -.35;
        controls.update();
        draw(now);
    }
    const size = () => {
        const { clientWidth: w, clientHeight: h } = host;
        if (!w || !h) return;
        renderer.setSize(w, h, false);
        camera.aspect = w / h;
        const far = Math.max(37, 52 / camera.aspect), way = camera.position.lengthSq() > 1 ? camera.position.clone().sub(controls.target).normalize() : new THREE.Vector3(.28, .55, .8).normalize();
        controls.target.set(0, -.1, .3);
        camera.position.copy(controls.target).addScaledVector(way, far);
        camera.updateProjectionMatrix();
    };
    const onPlay = () => { if (time >= 1) time = 0; playing = !playing; show(); };
    const onSlide = () => { playing = false; time = +slider.value / 100; show(); };
    button.addEventListener("click", onPlay);
    slider.addEventListener("input", onSlide);
    controls.addEventListener("start", () => { touched = true; });
    const resized = new ResizeObserver(size); resized.observe(host);
    const seen = new IntersectionObserver(([entry]) => { // no work while the model is off screen
        if (entry.isIntersecting === shown) return;
        shown = entry.isIntersecting;
        cancelAnimationFrame(frame);
        if (shown) { last = performance.now(); frame = requestAnimationFrame(loop); if (!reduced && time === 0) { playing = true; show(); } }
    });
    size(); shape(0); show(); seen.observe(host);

    return {
        dispose() {
            cancelAnimationFrame(frame); seen.disconnect(); resized.disconnect(); controls.dispose();
            owned.forEach(item => item.dispose()); renderer.dispose(); renderer.domElement.remove();
        },
    };
}
