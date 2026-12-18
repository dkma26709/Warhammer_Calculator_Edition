window.armyBuilder = {
    downloadJson: function (filename, jsonText) {
        const blob = new Blob([jsonText], { type: 'application/json' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = filename;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    },
    printPage: function () {
        window.print();
    },
    // Resolves to whether the write landed; a full quota or private mode refuses it.
    saveLocal: function (key, value) {
        try { localStorage.setItem(key, value); return true; } catch (_) { return false; }
    },
    loadLocal: function (key) {
        try { return localStorage.getItem(key); } catch (_) { return null; }
    },
    clearLocal: function (key) {
        try { localStorage.removeItem(key); return true; } catch (_) { return false; }
    },
    // Loads an image and resolves to [width, height], or null when it fails to load.
    imageSize: function (url) {
        return new Promise(function (resolve) {
            const img = new Image();
            img.onload = function () { resolve([img.naturalWidth, img.naturalHeight]); };
            img.onerror = function () { resolve(null); };
            img.src = url;
        });
    }
};
