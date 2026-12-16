// Sipariş ekranı: kargo firmasını hatırlama ve takip numarasını kameradan okuma (CSP: inline script yok).
(function () {
    'use strict';

    // Son kullanılan kargo firması bir sonraki siparişte hazır gelsin (sadece bu tarayıcıda).
    var carrier = document.querySelector('[data-remember="carrier"]');
    if (carrier) {
        try {
            var saved = window.localStorage.getItem('cs-admin-carrier');
            if (saved && !carrier.value) {
                carrier.value = saved;
            }

            carrier.form.addEventListener('submit', function () {
                if (carrier.value.trim()) {
                    window.localStorage.setItem('cs-admin-carrier', carrier.value.trim());
                }
            });
        } catch (e) { /* gizli sekmede depolama yoksa önemli değil */ }
    }

    // Barkod okuma: tarayıcı destekliyorsa (Android Chrome) düğme görünür; iPhone'da elle yazılır.
    var scan = document.querySelector('[data-scan]');
    var dialog = document.querySelector('[data-scanner]');
    if (!scan || !dialog || !('BarcodeDetector' in window) || !navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
        return;
    }

    var video = dialog.querySelector('video');
    var status = dialog.querySelector('[data-scanner-status]');
    var target = document.querySelector(scan.getAttribute('data-scan'));
    var stream = null;
    var timer = 0;
    var detector = null;
    scan.hidden = false;

    function stop() {
        window.clearTimeout(timer);
        if (stream) {
            stream.getTracks().forEach(function (track) { track.stop(); });
            stream = null;
        }
        video.srcObject = null;
    }

    function tick() {
        if (!stream) {
            return;
        }

        detector.detect(video).then(function (codes) {
            var code = codes.length > 0 ? String(codes[0].rawValue || '').trim() : '';
            if (code) {
                target.value = code;
                if (navigator.vibrate) {
                    navigator.vibrate(60);
                }
                dialog.close();
                target.focus();
                return;
            }
            timer = window.setTimeout(tick, 200);
        }, function () {
            timer = window.setTimeout(tick, 400);
        });
    }

    scan.addEventListener('click', function () {
        status.textContent = status.getAttribute('data-wait');
        dialog.showModal();
        try {
            detector = detector || new window.BarcodeDetector();
        } catch (e) {
            status.textContent = status.getAttribute('data-fail');
            return;
        }

        navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false }).then(function (media) {
            if (!dialog.open) {
                media.getTracks().forEach(function (track) { track.stop(); });
                return;
            }
            stream = media;
            video.srcObject = media;
            video.play().then(function () {
                status.textContent = status.getAttribute('data-ready');
                tick();
            }, function () { /* oynatılamadıysa kullanıcı kapatır */ });
        }, function () {
            status.textContent = status.getAttribute('data-denied');
        });
    });

    dialog.addEventListener('close', stop);
    dialog.addEventListener('click', function (event) {
        if (event.target === dialog) {
            dialog.close();
        }
    });
}());
