// Atajos de teclado del punto de venta (F1-F12). El WebView tiene desactivadas las teclas del
// navegador (F5 recargar, F12 herramientas), así que llegan aquí y se envían a la pantalla activa.
window.conposCaja = (() => {
    let destino = null;
    let registrado = false;

    function alPresionar(e) {
        if (destino && /^F([1-9]|1[0-2])$/.test(e.key)) {
            e.preventDefault();
            destino.invokeMethodAsync('AlPresionarAtajo', e.key);
        }
    }

    return {
        activarAtajos(referencia) {
            destino = referencia;
            if (!registrado) {
                document.addEventListener('keydown', alPresionar, true);
                registrado = true;
            }
        },
        desactivarAtajos() {
            destino = null;
        },
        // Desplaza la lista lo justo para que se vea la fila marcada (ventana de búsqueda con ↑/↓).
        mostrarElemento(id) {
            document.getElementById(id)?.scrollIntoView({ block: 'nearest' });
        },
    };
})();
