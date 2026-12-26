// Kadro düzeni (Dilim 16): sahadaki oyuncuyu parmakla ya da fareyle sürükle. Blazor'un HTML5 sürüklemesi dokunmatik ekranda
// çalışmadığı için pointer olayları. Yalnızca hareketi çizer ve bırakılan yeri .NET'e söyler; taşıma kuralı ve taslak C#'ta
// (LineupDraft). Kısa dokunuş sürükleme sayılmaz: tıklama olarak geçer ve dokun-dokun aynı işi yapar.
window.halisahaLineup = (function () {
    const threshold = 8; // px: bundan az hareket dokunuştur
    const handlers = new WeakMap();

    function attach(container, dotnet) {
        let drag = null;
        let swallowClick = false;

        function down(event) {
            const token = event.target.closest("[data-slot]");
            if (!token || token.disabled || !token.hasAttribute("data-movable")) {
                return;
            }
            drag = { token, from: token.dataset.slot, x: event.clientX, y: event.clientY, id: event.pointerId, moving: false };
        }

        function move(event) {
            if (!drag || event.pointerId !== drag.id) {
                return;
            }
            const dx = event.clientX - drag.x;
            const dy = event.clientY - drag.y;
            if (!drag.moving && Math.hypot(dx, dy) < threshold) {
                return;
            }
            if (!drag.moving) {
                drag.moving = true;
                drag.token.setPointerCapture(drag.id);
                container.classList.add("dragging");
                drag.token.classList.add("lifted");
            }
            event.preventDefault();
            drag.token.style.transform = `translate(calc(-50% + ${dx}px), calc(-50% + ${dy}px))`;
        }

        function up(event) {
            if (!drag || event.pointerId !== drag.id) {
                return;
            }
            const { token, from, moving } = drag;
            drag = null;
            if (!moving) {
                return;
            }
            token.style.transform = "";
            token.classList.remove("lifted");
            container.classList.remove("dragging");
            swallowClick = true;
            token.style.visibility = "hidden";
            const under = document.elementFromPoint(event.clientX, event.clientY);
            token.style.visibility = "";
            const target = under && under.closest("[data-slot]");
            if (target && container.contains(target) && target.dataset.slot !== from) {
                dotnet.invokeMethodAsync("Drop", from, target.dataset.slot);
            }
        }

        function click(event) {
            if (swallowClick) {
                swallowClick = false;
                event.stopPropagation();
                event.preventDefault();
            }
        }

        container.addEventListener("pointerdown", down);
        container.addEventListener("pointermove", move);
        container.addEventListener("pointerup", up);
        container.addEventListener("pointercancel", up);
        container.addEventListener("click", click, true);
        handlers.set(container, { down, move, up, click });
    }

    function detach(container) {
        const h = container && handlers.get(container);
        if (!h) {
            return;
        }
        container.removeEventListener("pointerdown", h.down);
        container.removeEventListener("pointermove", h.move);
        container.removeEventListener("pointerup", h.up);
        container.removeEventListener("pointercancel", h.up);
        container.removeEventListener("click", h.click, true);
        handlers.delete(container);
    }

    return { attach, detach };
})();
