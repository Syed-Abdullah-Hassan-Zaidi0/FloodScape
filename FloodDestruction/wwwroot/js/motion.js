// Animations: counting numbers and the satellite film on the home page.
const reduced = matchMedia("(prefers-reduced-motion: reduce)");
const ease = t => 1 - Math.pow(1 - t, 4);

/** Counts from zero to the number that is already in the element. The final text is always the original text. */
export function countUp(root, duration = 1100) {
    if (reduced.matches) return;
    for (const node of root.querySelectorAll("[data-count]")) {
        const text = node.firstChild, final = text?.data, match = final?.match(/[\d,]+/);
        if (!match) continue;
        const target = +match[0].replaceAll(",", ""), start = performance.now();
        let last = final;
        const step = now => {
            if (text.data !== last && now > start + 50) return; // the page changed the value meanwhile
            const t = Math.min(1, Math.max(0, (now - start) / duration));
            last = text.data = t < 1 ? final.replace(match[0], Math.round(target * ease(t)).toLocaleString("en-GB")) : final;
            if (t < 1) requestAnimationFrame(step);
        };
        requestAnimationFrame(step);
    }
}

/** Plays before, after and flood extent as one sequence, district by district, once. Buttons replay a district. */
export function playFilm(root) {
    const film = root.querySelector("[data-film]");
    const scenes = [...film.querySelectorAll("[data-scene]")], buttons = [...film.querySelectorAll("[data-play]")];
    const beam = film.querySelector(".beam"), date = film.querySelector("[data-date]");
    let run = 0, animations = [];
    const wait = ms => new Promise(resolve => setTimeout(resolve, ms));
    const animate = (node, frames, options) => {
        const animation = node.animate(frames, { fill: "both", easing: "cubic-bezier(.65,0,.2,1)", ...options });
        animations.push(animation);
        return animation.finished.catch(() => { });
    };

    async function play(scene) {
        const current = ++run, alive = () => current === run && film.isConnected;
        animations.forEach(a => a.cancel());
        animations = [];
        scenes.forEach(s => s.classList.toggle("on", s === scene));
        buttons.forEach(b => { b.ariaPressed = String(b.dataset.play === scene.dataset.scene); });
        const [pre, post, flood, caption] = [".pre", ".post", ".flood", "figcaption"].map(s => scene.querySelector(s));
        date.textContent = scene.dataset.after;
        if (reduced.matches) return false;

        [post, flood, caption].forEach(node => animations.push(node.animate({ opacity: 0 }, { duration: 1, fill: "both" })));
        await Promise.all([pre, post, flood].map(image => image.decode().catch(() => { })));
        if (!alive()) return false;
        date.textContent = scene.dataset.before;
        await animate(pre, [{ opacity: 0, transform: "scale(.94)" }, { opacity: 1, transform: "none" }], { duration: 700 });
        await wait(500);
        if (!alive()) return false;

        // The beam travels down like a satellite pass and uncovers the image taken after the flood.
        animate(post, [{ opacity: 1, clipPath: "inset(0 0 100% 0)" }, { opacity: 1, clipPath: "inset(0 0 0 0)" }], { duration: 1700 });
        setTimeout(() => { if (alive()) date.textContent = scene.dataset.after; }, 850);
        await animate(beam, [{ top: "0%", opacity: 0 }, { opacity: 1, offset: .08 }, { opacity: 1, offset: .92 }, { top: "100%", opacity: 0 }], { duration: 1700 });
        if (!alive()) return false;
        animate(flood, [{ opacity: 0, filter: "brightness(2.2)" }, { opacity: 1, filter: "brightness(1.6)", offset: .4 }, { opacity: 1, filter: "none" }], { duration: 1200 });
        animate(caption, [{ opacity: 0, transform: "translateY(16px)" }, { opacity: 1, transform: "none" }], { duration: 600, delay: 200 });
        countUp(caption);
        await wait(3800);
        return alive();
    }

    buttons.forEach(button => button.addEventListener("click", () => play(scenes.find(s => s.dataset.scene === button.dataset.play))));
    (async () => { for (const scene of scenes) if (!await play(scene)) return; })();
    return { dispose() { run++; animations.forEach(a => a.cancel()); } };
}

/** Marks every [data-reveal] element as seen when it scrolls into view. The stylesheet animates the change. */
export function reveal(root) {
    if (reduced.matches) return { dispose() { } };
    const visible = new IntersectionObserver(entries => {
        for (const entry of entries) {
            if (!entry.isIntersecting) continue;
            visible.unobserve(entry.target);
            entry.target.classList.add("seen");
            countUp(entry.target);
        }
    }, { threshold: .12 });
    const watch = () => root.querySelectorAll("[data-reveal]:not(.seen)").forEach(node => visible.observe(node));
    const added = new MutationObserver(watch); // content that arrives after the first render
    added.observe(root, { childList: true, subtree: true });
    watch();
    root.classList.add("motion");
    return { dispose() { visible.disconnect(); added.disconnect(); } };
}
