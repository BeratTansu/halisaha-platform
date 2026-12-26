// Maç linkini paylaş (Dilim 13): telefonda sistemin paylaşım menüsü, yoksa panoya kopyala.
// Hiç fırlatmaz: "shared" | "copied" | "cancelled" | "failed".
window.halisahaShare = {
    share: async function (url, title) {
        if (navigator.share) {
            try {
                await navigator.share({ title: title, url: url });
                return "shared";
            } catch (error) {
                if (error && error.name === "AbortError") {
                    return "cancelled";
                }
            }
        }
        try {
            await navigator.clipboard.writeText(url);
            return "copied";
        } catch {
            return "failed";
        }
    },
};
