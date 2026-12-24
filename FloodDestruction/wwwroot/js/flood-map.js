// The interactive map of the monitoring page: layers, opacity, legend, swipe and split comparison.
const LAYERS = [
    { id: "flood", name: "Flood extent", on: true, pane: "results", colour: "#2a78d6" },
    { id: "water", name: "Permanent water", on: true, pane: "results", colour: "#0b3c6f" },
    { id: "flood-cropland", name: "Flooded cropland", on: false, pane: "results", colour: "#eda100" },
    { id: "flood-builtup", name: "Flooded built-up land", on: false, pane: "results", colour: "#e34948" },
    { id: "post", name: "Radar, after", on: true, pane: "post", scale: ["Dark: water", "Bright: buildings"], ramp: "#000,#fff" },
    { id: "post10", name: "Radar, after, full detail", on: false, pane: "post", tiles: "postTiles" },
    { id: "pre", name: "Radar, before", on: false, pane: "pre", scale: ["Dark: water", "Bright: buildings"], ramp: "#000,#fff" },
    { id: "pre10", name: "Radar, before, full detail", on: false, pane: "pre", tiles: "preTiles" },
    { id: "change", name: "Radar change", on: false, pane: "post", scale: ["10 dB darker", "10 dB brighter"], ramp: "#1c5cab,#f0efec,#b3302f" },
    { id: "elevation", name: "Elevation", on: false, pane: "post", scale: ["Low", "High"], ramp: "#f3ead8,#5b3a1e" },
];
const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
const MODES = [["single", "Single map"], ["swipe", "Swipe"], ["split", "Side by side"]];

function element(tag, properties = {}, ...children) {
    const node = Object.assign(document.createElement(tag), properties);
    node.append(...children);
    return node;
}

function createMap(host) {
    const map = L.map(host, { zoomSnap: 0.5, maxZoom: 16, minZoom: 6, zoomControl: false }).setView([27.6, 68.7], 9);
    L.control.zoom({ position: "topleft" }).addTo(map);
    L.control.scale({ imperial: false }).addTo(map);
    ["pre", "post", "results", "boundary"].forEach((name, i) => { map.createPane(name).style.zIndex = 410 + i * 10; });
    map.getPane("boundary").style.pointerEvents = "none";
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
        maxZoom: 19, className: "basemap",
        attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors. Contains modified Copernicus Sentinel data',
    }).addTo(map);
    return map;
}

export async function createFloodMap(host) {
    const mainHost = element("div", { className: "map" });
    const sideHost = element("div", { className: "map side", hidden: true });
    const divider = element("div", { className: "swipe-line", hidden: true });
    const slider = element("input", { type: "range", min: 0, max: 100, step: 0.5, value: 50, className: "swipe-range", hidden: true, ariaLabel: "Move the line between before and after" });
    const labels = [element("span", { className: "map-label left", hidden: true }), element("span", { className: "map-label right", hidden: true })];
    const toolbar = element("div", { className: "map-tools" });
    const panel = element("details", { className: "layer-panel", open: window.innerWidth > 700 });
    const legend = element("div", { className: "map-legend" });
    host.replaceChildren(sideHost, mainHost, divider, slider, ...labels, toolbar, panel, legend);

    const main = createMap(mainHost);
    let side = null;
    const state = Object.fromEntries(LAYERS.map(l => [l.id, { on: l.on, opacity: 1 }]));
    let fitted = false;
    let mode = "single", analysis = null, district = null, drawn = [];

    const boundaries = await fetch("/api/districts.geojson").then(r => { if (!r.ok) throw new Error("The district boundaries could not be loaded."); return r.json(); });
    const outline = L.geoJSON(boundaries, { pane: "boundary", interactive: false }).addTo(main);
    let sideOutline = null;
    const outlineStyle = f => ({ color: f.properties.code === district ? "#101b3b" : "#6b7894", weight: f.properties.code === district ? 3 : 1, fill: false });

    const resize = new ResizeObserver(() => { main.invalidateSize(); side?.invalidateSize(); clip(); });
    resize.observe(host);

    function sideMap() {
        if (side) return side;
        side = createMap(sideHost);
        sideOutline = L.geoJSON(boundaries, { pane: "boundary", interactive: false, style: outlineStyle }).addTo(side);
        let syncing = false;
        const follow = (from, to) => from.on("move", () => {
            if (syncing || mode !== "split") return;
            syncing = true;
            to.setView(from.getCenter(), from.getZoom(), { animate: false });
            syncing = false;
        });
        follow(main, side);
        follow(side, main);
        return side;
    }

    function addLayer(map, layer, opacity, fresh) {
        const pane = layer.pane;
        const bounds = [[analysis.south, analysis.west], [analysis.north, analysis.east]];
        const items = layer.tiles
            ? analysis[layer.tiles].map(url => L.tileLayer(url, { pane, opacity, minZoom: 9, bounds, maxZoom: 16, maxNativeZoom: 15 }))
            : [L.imageOverlay(`/api/analyses/${analysis.id}/layers/${layer.id}.png`, bounds, { pane, opacity, className: "raster", alt: layer.name })];
        items.forEach(item => { item.addTo(map); if (fresh) item.getElement?.()?.classList.add("fresh"); drawn.push([layer.id, item]); });
    }

    // In the comparison modes one side always shows "before" and the other "after".
    function visible(layer) {
        const compare = mode !== "single";
        if (compare && layer.id === "pre") return !state.pre10.on;
        if (compare && layer.id === "post") return !state.post10.on;
        if (compare && (layer.id === "change" || layer.id === "elevation")) return false;
        return state[layer.id].on;
    }

    function draw(fresh = false) {
        drawn.forEach(([, item]) => item.remove());
        drawn = [];
        const split = mode === "split", swipe = mode === "swipe";
        sideHost.hidden = !split;
        host.classList.toggle("split", split);
        [divider, slider].forEach(node => { node.hidden = !swipe || !analysis; });
        labels.forEach((node, i) => {
            node.hidden = mode === "single" || !analysis;
            if (analysis) node.textContent = i === 0 ? `Before: ${analysis.preLabel}` : `After: ${analysis.postLabel}`;
        });
        if (split) sideMap();
        main.invalidateSize();
        if (split) { side.invalidateSize(); side.setView(main.getCenter(), main.getZoom(), { animate: false }); }
        if (analysis)
            for (const layer of LAYERS.filter(visible))
                addLayer(split && layer.pane === "pre" ? side : main, layer, state[layer.id].opacity, fresh);
        clip();
        drawLegend();
    }

    function clip() {
        const panes = { pre: main.getPane("pre"), post: main.getPane("post"), results: main.getPane("results") };
        if (mode !== "swipe") { Object.values(panes).forEach(p => { p.style.clip = ""; }); return; }
        const size = main.getSize(), x = size.x * slider.value / 100;
        const start = main.containerPointToLayerPoint([0, 0]), end = main.containerPointToLayerPoint(size);
        const middle = start.x + x;
        panes.pre.style.clip = `rect(${start.y}px,${middle}px,${end.y}px,${start.x}px)`;
        panes.post.style.clip = panes.results.style.clip = `rect(${start.y}px,${end.x}px,${end.y}px,${middle}px)`;
        divider.style.left = `${x}px`;
    }

    function drawPanel() {
        panel.querySelectorAll("div").forEach(n => n.remove());
        for (const layer of LAYERS) {
            const box = element("input", { type: "checkbox", checked: state[layer.id].on });
            const opacity = element("input", { type: "range", min: 0.1, max: 1, step: 0.05, value: state[layer.id].opacity, ariaLabel: `Opacity of ${layer.name}`, title: "Opacity", disabled: !state[layer.id].on });
            box.addEventListener("change", () => { state[layer.id].on = box.checked; opacity.disabled = !box.checked; draw(); });
            opacity.addEventListener("input", () => { state[layer.id].opacity = +opacity.value; drawn.filter(([id]) => id === layer.id).forEach(([, item]) => item.setOpacity(+opacity.value)); });
            panel.append(element("div", {}, element("label", {}, box, ` ${layer.name}`), opacity));
        }
    }

    function drawLegend() {
        legend.hidden = !analysis;
        if (!analysis) return;
        legend.replaceChildren(...LAYERS.filter(l => visible(l) && (l.colour || l.scale)).filter((l, i, all) => !(l.id === "pre" && all.some(o => o.id === "post"))).map(layer => {
            if (layer.colour) {
                const swatch = element("i");
                swatch.style.background = layer.colour;
                return element("div", {}, swatch, layer.name);
            }
            const ramp = element("i", { className: "ramp" });
            ramp.style.background = `linear-gradient(90deg,${layer.ramp})`;
            const name = layer.id === "post" || layer.id === "pre" ? "Radar signal" : layer.name;
            return element("div", { className: "scale" }, name, ramp, element("small", {}, element("span", { textContent: layer.scale[0] }), element("span", { textContent: layer.scale[1] })));
        }));
    }

    for (const [id, name] of MODES) {
        const button = element("button", { type: "button", textContent: name, ariaPressed: String(id === mode) });
        button.addEventListener("click", () => {
            mode = id;
            [...toolbar.children].forEach(b => { b.ariaPressed = String(b === button); });
            draw();
        });
        toolbar.append(button);
    }
    panel.append(element("summary", { textContent: "Layers" }));
    drawPanel();
    slider.addEventListener("input", clip);
    main.on("move zoom viewreset zoomend resize", clip);

    return {
        show(code, layers) {
            const moved = code !== district;
            district = code;
            const fresh = layers?.id !== analysis?.id;
            analysis = layers;
            outline.setStyle(outlineStyle);
            sideOutline?.setStyle(outlineStyle);
            draw(fresh);
            if (moved) outline.eachLayer(l => { if (l.feature.properties.code === code) { main[fitted ? "flyToBounds" : "fitBounds"](l.getBounds(), { padding: [20, 20], duration: 0.9, animate: fitted && !reducedMotion.matches }); fitted = true; } });
        },
        dispose() {
            resize.disconnect();
            main.remove();
            side?.remove();
            host.replaceChildren();
        },
    };
}
