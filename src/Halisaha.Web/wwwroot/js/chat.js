// Sohbet (Dilim 32): yeni mesaj gelince sayfanın sonuna in; yukarıda eskileri okuyan yerinde kalır (force: ilk açılış ve kendi mesajı).
// Dilim 33: "görüldü" yalnızca sayfa ekrandayken ve sonu görünürken; arka plandaki sekme mesajı görmüş sayılmaz.
window.halisahaChat = (function () {
    const nearEnd = () => document.body.scrollHeight - window.scrollY - window.innerHeight < 300;
    const canSee = () => document.visibilityState === "visible" && nearEnd();
    const watching = {}; // sohbet başına bir dinleyici: bir sohbetten ötekine geçerken biri diğerininkini kapatmasın

    return {
        toEnd: function (force) {
            if (force || nearEnd()) {
                window.scrollTo({ top: document.body.scrollHeight });
            }
        },
        canSee: canSee,
        // Sayfa yeniden görününce (telefon uykudan döndü, sekmeye gelindi) Returned; aşağı inilip son görününce Look.
        watch: function (id, page) {
            let seeing = canSee();
            const look = () => {
                const now = canSee();
                if (now && !seeing) {
                    page.invokeMethodAsync("Look");
                }
                seeing = now;
            };
            const returned = () => {
                seeing = canSee();
                if (document.visibilityState === "visible") {
                    page.invokeMethodAsync("Returned");
                }
            };
            window.addEventListener("scroll", look, { passive: true });
            document.addEventListener("visibilitychange", returned);
            watching[id] = () => {
                window.removeEventListener("scroll", look);
                document.removeEventListener("visibilitychange", returned);
            };
        },
        unwatch: function (id) {
            watching[id]?.();
            delete watching[id];
        },
    };
})();
