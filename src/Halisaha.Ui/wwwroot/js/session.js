// Oturum yenileme (Dilim 12, Karar 16 karar 3B). Refresh token HttpOnly çerezde: bu kod onu göremez, yalnızca
// tarayıcı isteğe ekler. Aynı anda açılan sekmeler sekmeler arası kilitle (Web Locks) sırayla yeniler; ilkinin
// aldığı yeni çerez ötekinin isteğine gider ve sunucu kimseyi "çalınmış token" sanmaz.
// Sonuç: 200'de { userId, accessToken, expiresIn }, 401'de null. Ağ hatasında fetch fırlatır; .NET tarafı bunu
// "ulaşılamadı" sayar ve oturumu kapatmaz.
window.halisahaSession = {
    refresh: async function () {
        const refreshOnce = async () => {
            const response = await fetch("/api/auth/refresh", {
                method: "POST",
                credentials: "same-origin",
                cache: "no-store",
            });
            if (response.status === 200) {
                return await response.json();
            }
            if (response.status === 401) {
                return null;
            }
            throw new Error(`refresh failed with ${response.status}`);
        };

        if (navigator.locks && navigator.locks.request) {
            return await navigator.locks.request("halisaha-refresh", refreshOnce);
        }

        return await refreshOnce();
    },
};
