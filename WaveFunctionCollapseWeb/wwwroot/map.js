window.mapCoordinates = {
    getSize(element) {
        const rect = element.getBoundingClientRect();
        return {x: rect.width, y: rect.height};
    },
    getCell(element, clientX, clientY, columns, rows) {
        const rect = element.getBoundingClientRect();
        const x = clientX - rect.left;
        const y = clientY - rect.top;
        if (rect.width <= 0 || rect.height <= 0 || x < 0 || y < 0 ||
            x >= rect.width || y >= rect.height) {
            return null;
        }
        return {
            x: Math.min(columns - 1, Math.floor(x / rect.width * columns)),
            y: Math.min(rows - 1, Math.floor(y / rect.height * rows))
        };
    }
};

window.projectFiles = {
    download(name, type, text) {
        const url = URL.createObjectURL(new Blob([text], {type}));
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = name;
        document.body.appendChild(anchor);
        anchor.click();
        anchor.remove();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
    }
};
