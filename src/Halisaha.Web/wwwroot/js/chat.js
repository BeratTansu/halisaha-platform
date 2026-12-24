// Sohbet (Dilim 32): yeni mesaj gelince sayfanın sonuna in; yukarıda eskileri okuyan yerinde kalır (force: ilk açılış ve kendi mesajı).
window.halisahaChat = {
    toEnd: function (force) {
        const left = document.body.scrollHeight - window.scrollY - window.innerHeight;
        if (force || left < 300) {
            window.scrollTo({ top: document.body.scrollHeight });
        }
    },
};
