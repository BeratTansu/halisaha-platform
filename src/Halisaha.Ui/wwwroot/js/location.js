// Cihaz konumu (Dilim 13, karar 1A): yalnızca kullanıcı "Yakınımda"ya dokununca çağrılır, açılışta değil.
// Konum saklanmaz; arama isteğinin gövdesinde bir kez gider. Sonuç her zaman bir nesne, hiç fırlatmaz:
// { ok: true, latitude, longitude } ya da { ok: false, reason: "denied" | "unavailable" | "timeout" | "unsupported" }.
window.halisahaLocation = {
    current: function () {
        return new Promise(function (resolve) {
            if (!("geolocation" in navigator)) {
                resolve({ ok: false, reason: "unsupported" });
                return;
            }
            navigator.geolocation.getCurrentPosition(
                function (position) {
                    resolve({ ok: true, latitude: position.coords.latitude, longitude: position.coords.longitude });
                },
                function (error) {
                    const reason = error.code === 1 ? "denied" : error.code === 3 ? "timeout" : "unavailable";
                    resolve({ ok: false, reason: reason });
                },
                // Mahalle ölçeği yeter: GPS'i zorlamaz, 5 dakikalık konumu yeniden kullanır, 10 sn'de vazgeçer.
                { enableHighAccuracy: false, maximumAge: 300000, timeout: 10000 });
        });
    },
};
