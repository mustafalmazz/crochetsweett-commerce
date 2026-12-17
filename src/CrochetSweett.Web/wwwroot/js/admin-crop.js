// Fotoğraf kırpma (admin). Çerçeve sitenin kart oranında (4:5) sabittir; fotoğraf parmakla/fareyle kaydırılır,
// iki parmakla ya da alttaki çubukla büyütülür. Seçilen bölge "x,y,genişlik,yükseklik" oranı olarak gizli alana yazılır;
// sunucu fotoğrafın aslını saklar, sitede her boyutta bu bölgeyi gösterir. Yüklemeden önce fotoğraflar telefonda
// küçültülür (uzun kenar en çok 2400 px) ki yükleme hızlı olsun. CSP: inline script/style yok; stil JS ile verilir.
(function () {
    'use strict';

    var RATIO = 5 / 4;      // yükseklik / genişlik
    var MAX_ZOOM = 4;
    var MAX_EDGE = 2400;

    function clamp(v, min, max) { return Math.min(Math.max(v, min), max); }

    function fmt(v) { return (Math.round(v * 100000) / 100000).toFixed(5).replace(/0+$/, '').replace(/\.$/, '.0'); }

    // host: boş bir kap. src: görsel adresi (data: ya da site/Cloudinary). output: gizli input. initial: "x,y,w,h" ya da boş.
    function Cropper(host, src, output, initial) {
        host.classList.add('cropper');
        host.textContent = '';
        var frame = document.createElement('div');
        frame.className = 'cropper__frame';
        var img = document.createElement('img');
        img.alt = '';
        img.draggable = false;
        frame.appendChild(img);
        var zoom = document.createElement('input');
        zoom.type = 'range';
        zoom.min = '1';
        zoom.max = String(MAX_ZOOM);
        zoom.step = '0.01';
        zoom.value = '1';
        zoom.className = 'cropper__zoom';
        zoom.setAttribute('aria-label', 'Yakınlaştır');
        host.appendChild(frame);
        host.appendChild(zoom);

        // Durum oran olarak tutulur (kap boyutu değişse de bölge aynı kalır).
        var state = { x: 0, y: 0, w: 1 };   // w: çerçevenin fotoğraf genişliğine oranı
        var nw = 0, nh = 0;

        function heightRatio(w) { return w * RATIO * nw / nh; }   // çerçevenin fotoğraf yüksekliğine oranı
        function maxW() { return Math.min(1, nh / (nw * RATIO)); } // en uzak (zoom 1) çerçeve genişliği oranı

        function normalize() {
            state.w = clamp(state.w, maxW() / MAX_ZOOM, maxW());
            state.x = clamp(state.x, 0, 1 - state.w);
            state.y = clamp(state.y, 0, 1 - heightRatio(state.w));
        }

        function render() {
            if (!nw) { return; }
            normalize();
            var W = frame.clientWidth;
            var dw = W / state.w;
            var dh = dw * nh / nw;
            img.style.width = dw + 'px';
            img.style.height = dh + 'px';
            img.style.transform = 'translate(' + (-state.x * dw) + 'px,' + (-state.y * dh) + 'px)';
            zoom.value = String(maxW() / state.w);
            output.value = [fmt(state.x), fmt(state.y), fmt(state.w), fmt(heightRatio(state.w))].join(',');
        }

        // Odak noktası sabit kalacak şekilde yakınlaştır (fx, fy: çerçeve içindeki oran 0–1).
        function zoomTo(newW, fx, fy) {
            var hr = heightRatio(state.w);
            var cx = state.x + fx * state.w;
            var cy = state.y + fy * hr;
            state.w = clamp(newW, maxW() / MAX_ZOOM, maxW());
            state.x = cx - fx * state.w;
            state.y = cy - fy * heightRatio(state.w);
            render();
        }

        img.addEventListener('load', function () {
            nw = img.naturalWidth;
            nh = img.naturalHeight;
            var parts = (initial || '').split(',').map(Number);
            if (parts.length === 4 && parts.every(function (n) { return isFinite(n); }) && parts[2] > 0) {
                state = { x: parts[0], y: parts[1], w: parts[2] };
            } else {
                state.w = maxW();
                state.x = (1 - state.w) / 2;
                state.y = (1 - heightRatio(state.w)) / 2;
            }
            render();
        });
        img.addEventListener('error', function () {
            host.textContent = 'Fotoğraf burada gösterilemiyor; sitede ortadan kırpılarak görünecek.';
            output.value = '';
        });
        img.src = src;

        // Sürükleme ve iki parmakla yakınlaştırma.
        var pointers = {};
        var last = null;
        frame.addEventListener('pointerdown', function (e) {
            frame.setPointerCapture(e.pointerId);
            pointers[e.pointerId] = { x: e.clientX, y: e.clientY };
            last = null;
            e.preventDefault();
        });
        frame.addEventListener('pointermove', function (e) {
            if (!pointers[e.pointerId] || !nw) { return; }
            var prev = pointers[e.pointerId];
            pointers[e.pointerId] = { x: e.clientX, y: e.clientY };
            var ids = Object.keys(pointers);
            var W = frame.clientWidth;
            var dw = W / state.w;
            if (ids.length === 1) {
                state.x -= (e.clientX - prev.x) / dw;
                state.y -= (e.clientY - prev.y) / (dw * nh / nw);
                render();
            } else if (ids.length === 2) {
                var a = pointers[ids[0]], b = pointers[ids[1]];
                var dist = Math.hypot(a.x - b.x, a.y - b.y);
                var rect = frame.getBoundingClientRect();
                var fx = clamp(((a.x + b.x) / 2 - rect.left) / rect.width, 0, 1);
                var fy = clamp(((a.y + b.y) / 2 - rect.top) / rect.height, 0, 1);
                if (last) { zoomTo(state.w * last / dist, fx, fy); }
                last = dist;
            }
        });
        function release(e) { delete pointers[e.pointerId]; last = null; }
        frame.addEventListener('pointerup', release);
        frame.addEventListener('pointercancel', release);
        frame.addEventListener('wheel', function (e) {
            e.preventDefault();
            var rect = frame.getBoundingClientRect();
            zoomTo(state.w * (e.deltaY > 0 ? 1.08 : 1 / 1.08), (e.clientX - rect.left) / rect.width, (e.clientY - rect.top) / rect.height);
        }, { passive: false });
        zoom.addEventListener('input', function () { zoomTo(maxW() / Number(zoom.value), 0.5, 0.5); });
        window.addEventListener('resize', render);
        return { render: render };
    }

    // Kapalı <details> içindeki kırpıcı açılınca ölçülür.
    document.addEventListener('toggle', function (e) {
        if (e.target instanceof HTMLDetailsElement && e.target.open) {
            e.target.querySelectorAll('[data-cropper]').forEach(function (host) {
                if (!host.cropper) {
                    var out = host.closest('form').querySelector('[data-crop-value]');
                    host.cropper = Cropper(host, host.getAttribute('data-src'), out, out.value);
                } else {
                    host.cropper.render();
                }
            });
        }
    }, true);

    // Fotoğraf seçimi: küçült, her biri için kırpıcı göster.
    function readAsDataUrl(file) {
        return new Promise(function (resolve, reject) {
            var reader = new FileReader();
            reader.onload = function () { resolve(reader.result); };
            reader.onerror = reject;
            reader.readAsDataURL(file);
        });
    }

    function loadImage(src) {
        return new Promise(function (resolve, reject) {
            var img = new Image();
            img.onload = function () { resolve(img); };
            img.onerror = reject;
            img.src = src;
        });
    }

    // Küçültülmüş JPEG (File) ve önizleme adresi; çözülemeyen biçimde (ör. Android'de HEIC) asıl dosya, önizleme yok.
    function prepare(file) {
        return readAsDataUrl(file).then(loadImage).then(function (img) {
            var scale = Math.min(1, MAX_EDGE / Math.max(img.naturalWidth, img.naturalHeight));
            if (scale === 1 && /jpe?g$/i.test(file.type) && file.size < 3 * 1024 * 1024) {
                return { file: file, preview: img.src };
            }
            var canvas = document.createElement('canvas');
            canvas.width = Math.round(img.naturalWidth * scale);
            canvas.height = Math.round(img.naturalHeight * scale);
            canvas.getContext('2d').drawImage(img, 0, 0, canvas.width, canvas.height);
            var preview = canvas.toDataURL('image/jpeg', 0.88);
            return new Promise(function (resolve) {
                canvas.toBlob(function (blob) {
                    var name = file.name.replace(/\.[^.]+$/, '') + '.jpg';
                    resolve({ file: blob ? new File([blob], name, { type: 'image/jpeg' }) : file, preview: blob ? preview : null });
                }, 'image/jpeg', 0.88);
            });
        }).catch(function () { return { file: file, preview: null }; });
    }

    document.querySelectorAll('[data-photo-input]').forEach(function (input) {
        var form = input.form;
        var list = form.querySelector('[data-photo-crops]');
        var busy = false;
        input.addEventListener('change', function () {
            var files = Array.prototype.slice.call(input.files || []);
            list.textContent = '';
            if (!files.length) { return; }
            // Ürün başına fotoğraf sınırı: fazlası seçilirse ilk N tanesi alınır ve hemen söylenir (yükleme sonrası hata yerine).
            var max = Number(input.getAttribute('data-max-photos'));
            var note = null;
            if (max > 0 && files.length > max) {
                note = 'En fazla ' + max + ' fotoğraf ekleyebilirsiniz. Seçtiğiniz ' + files.length + ' fotoğraftan ilk ' + max + ' tanesi alındı.';
                files = files.slice(0, max);
            }
            busy = true;
            list.textContent = 'Fotoğraflar hazırlanıyor…';
            Promise.all(files.map(prepare)).then(function (prepared) {
                list.textContent = '';
                if (note) {
                    var warn = document.createElement('p');
                    warn.className = 'field__error';
                    warn.setAttribute('role', 'alert');
                    warn.textContent = note;
                    list.appendChild(warn);
                }
                if (window.DataTransfer) {
                    try {
                        var dt = new DataTransfer();
                        prepared.forEach(function (p) { dt.items.add(p.file); });
                        input.files = dt.files;
                    } catch (e) { /* desteklenmiyorsa asıl dosyalar gider */ }
                }
                prepared.forEach(function (p, i) {
                    var item = document.createElement('div');
                    item.className = 'photo-crop';
                    var title = document.createElement('p');
                    title.className = 'small';
                    title.textContent = (i === 0 ? 'Kapak · ' : '') + (i + 1) + '. fotoğraf';
                    var host = document.createElement('div');
                    var out = document.createElement('input');
                    out.type = 'hidden';
                    out.name = 'crops';
                    item.appendChild(title);
                    item.appendChild(host);
                    item.appendChild(out);
                    list.appendChild(item);
                    if (p.preview) {
                        Cropper(host, p.preview, out, '');
                    } else {
                        host.textContent = 'Önizleme yok; fotoğraf sitede ortadan kırpılarak görünecek.';
                    }
                });
                if (prepared.length) {
                    var hint = document.createElement('p');
                    hint.className = 'field__hint';
                    hint.textContent = 'Fotoğrafı parmağınızla kaydırın, iki parmakla ya da çubukla büyütün. Çerçevede görünen kısım sitede görünür.';
                    list.insertBefore(hint, list.firstChild);
                }
                busy = false;
            });
        });
        form.addEventListener('submit', function (e) {
            if (busy) { e.preventDefault(); }
        });
    });
}());
