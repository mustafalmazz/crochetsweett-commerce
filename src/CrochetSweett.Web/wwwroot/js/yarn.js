// Ortak yün: ana sayfadaki zincir (chain.js) ve sipariş takibindeki örgü (knit.js) aynı ipten çizilir.
// Lifler tek tek çizilip dokuya dönüştürülür; ek kütüphane ve resim dosyası yok.
(function () {
    'use strict';

    var TAU = Math.PI * 2;
    var ROSE = ['#6A3148', '#7C3B54', '#8E4861', '#9F566F', '#AF667E', '#BD788E', '#CA8C9F', '#D7A2B1', '#E4BAC6']; // ponponla aynı yün (pompom.js)

    function smooth(t) {
        t = Math.max(0, Math.min(1, t));
        return t * t * (3 - 2 * t);
    }

    function sheet(width, height, detail) {
        var c = document.createElement('canvas');
        c.width = Math.ceil(width * detail);
        c.height = Math.ceil(height * detail);
        var g = c.getContext('2d');
        g.scale(detail, detail);
        g.lineCap = 'round';
        g.lineJoin = 'round';
        return g;
    }

    // İlmek: dar ucu bir önceki ilmeğin içinden çıkar, iki kolu açılıp sağda yuvarlak bir başta birleşir.
    function loop(length, radius, open) {
        return function (t) {
            var side = t < 0.5 ? -1 : 1, u = 1 - Math.abs(t - 0.5) * 2; // 0 dipte, 1 başta
            var angle = u * Math.PI / 2;
            return { x: Math.sin(angle) * (length - radius * 2) + radius, y: side * (0.75 + Math.pow(Math.sin(Math.pow(u, 1.12) * Math.PI), 0.8) * open) * (u > 0.985 ? (1 - u) / 0.015 : 1) };
        };
    }

    // Yumak: üst üste sarılmış ip katları. Işık sol üstten gelir.
    function ball(wool, radius, detail) {
        var size = radius * 2 + 8, g = sheet(size, size, detail), thick = Math.max(1.5, radius * 0.1);
        g.translate(size / 2, size / 2);
        g.save();
        g.beginPath();
        g.arc(0, 0, radius, 0, TAU);
        g.clip();
        g.fillStyle = wool.shade(0.1);
        g.fillRect(-radius, -radius, radius * 2, radius * 2);
        // Her kat: yönü, kapladığı aralık (yarıçapın oranı) ve ipin kavisi
        [[0.5, -1, 1, 0.32], [-0.75, -0.95, 0.35, 0.4], [1.75, -0.35, 0.75, 0.3], [-0.2, -0.3, 0.3, 0.22]].forEach(function (coat) {
            g.save();
            g.rotate(coat[0]);
            for (var at = coat[1] * radius; at <= coat[2] * radius; at += thick * 1.75) {
                wind(at, coat[3]);
            }
            g.restore();
        });
        g.restore();

        function wind(at, bend) {
            var half = Math.sqrt(Math.max(0, radius * radius - at * at));
            if (half < 3) {
                return;
            }
            g.strokeStyle = 'rgba(30,14,24,0.28)';
            g.lineWidth = thick * 2.5;
            g.beginPath();
            g.moveTo(-half, at);
            g.quadraticCurveTo(0, at + radius * bend * 2, half, at);
            g.stroke();
            wool.rope(g, function (t) { return { x: (t * 2 - 1) * half, y: at + radius * bend * 4 * t * (1 - t) }; }, half * 2.1, thick, { pitch: thick * 3.7, phase: wool.random() * TAU, fibres: 18, fluff: 0.1 });
        }

        // Küre gölgesi: yalnızca ipin üstüne
        g.globalCompositeOperation = 'source-atop';
        var light = g.createRadialGradient(-radius * 0.38, -radius * 0.42, radius * 0.1, 0, 0, radius * 1.05);
        [[0, 'rgba(255,246,238,0.26)'], [0.42, 'rgba(255,246,238,0)'], [0.72, 'rgba(38,18,32,0.12)'], [1, 'rgba(38,18,32,0.5)']].forEach(function (stop) { light.addColorStop(stop[0], stop[1]); });
        g.fillStyle = light;
        g.fillRect(-size / 2, -size / 2, size, size);
        g.globalCompositeOperation = 'source-over';
        // Kenardan taşan kısa tüyler
        for (var i = 0; i < radius * 2.2; i++) {
            var a = wool.random() * TAU, far = radius + wool.random() * 1.8, lean = a + (wool.random() - 0.5) * 0.25;
            g.globalAlpha = 0.25 + wool.random() * 0.25;
            g.strokeStyle = wool.shade(0.35 + wool.random() * 0.4);
            g.lineWidth = 0.2;
            g.beginPath();
            g.moveTo(Math.cos(a) * (radius - 0.8), Math.sin(a) * (radius - 0.8));
            g.lineTo(Math.cos(lean) * far, Math.sin(lean) * far);
            g.stroke();
        }
        g.globalAlpha = 1;
        return g.canvas;
    }

    // Bir renkteki yün. tones: en koyudan en açığa renkler. Rastgelelik tohumlu: her açılışta aynı görünür.
    function wool(TONES) {
        var seed = 11;
        function reseed() {
            seed = 11;
        }

        function random() {
            seed = (seed * 16807) % 2147483647;
            return seed / 2147483647;
        }

        // Renk: 0 en koyu, 1 en açık; tonlar arası yumuşak.
        var shades = [];
        for (var n = 0; n <= 64; n++) {
            shades.push(mixed(n / 64 * (TONES.length - 1)));
        }

        function mixed(at) {
            var low = Math.min(TONES.length - 2, Math.floor(at)), mix = at - low;
            return 'rgb(' + [1, 3, 5].map(function (from) {
                return Math.round(parseInt(TONES[low].slice(from, from + 2), 16) * (1 - mix) + parseInt(TONES[low + 1].slice(from, from + 2), 16) * mix);
            }).join(',') + ')';
        }

        function shade(value) {
            return shades[Math.round(Math.max(0, Math.min(1, value)) * 64)];
        }

        // Verilen yol boyunca bükülmüş ip: lifler ipin çevresinde döner, ışık sol üstten gelir.
        function rope(g, at, length, radius, options) {
            var fibres = options.fibres || 30, bits = [], step = 0.7, count = Math.ceil(length / step), points = [];
            for (var p = 0; p <= count; p++) {
                var here = at(p / count), next = at(Math.min(1, p / count + 0.01)), prev = at(Math.max(0, p / count - 0.01));
                var dx = next.x - prev.x, dy = next.y - prev.y, far = Math.hypot(dx, dy) || 1;
                points.push({ x: here.x, y: here.y, nx: -dy / far, ny: dx / far });
            }
            g.strokeStyle = shade(0.14);
            g.lineWidth = radius * 2;
            g.beginPath();
            points.forEach(function (q, i) { if (i) { g.lineTo(q.x, q.y); } else { g.moveTo(q.x, q.y); } });
            g.stroke();
            for (var f = 0; f < fibres; f++) {
                var ply = f % 2, off = Math.sqrt(random()) * 0.5, own = random() * TAU, tone = (random() - 0.5) * 0.2, width = 0.2 + random() * 0.16, last = null;
                for (var i = 0; i <= count; i++) {
                    // İki kat birbirine sarılır; her katın içindeki lifler de kendi çevresinde döner.
                    var turn = i / count * length * TAU / options.pitch + ply * Math.PI + (options.phase || 0), inner = own - turn * 2;
                    var across = (Math.cos(turn) * 0.5 + Math.cos(inner) * off), depth = (Math.sin(turn) * 0.5 + Math.sin(inner) * off);
                    var q = points[i], spot = { x: q.x + q.nx * across * radius, y: q.y + q.ny * across * radius };
                    if (last && depth > -0.3) {
                        var facing = -(q.nx * 0.35 + q.ny * 0.75) * across;
                        bits.push({ z: depth, x0: last.x, y0: last.y, x1: spot.x, y1: spot.y, width: width, light: 0.47 + facing * 0.34 + depth * 0.24 + tone + (options.light ? options.light(i / count) : 0) });
                    }
                    last = spot;
                }
            }
            bits.sort(function (a, b) { return a.z - b.z; });
            bits.forEach(function (bit) {
                g.strokeStyle = shade(bit.light);
                g.lineWidth = bit.width;
                g.beginPath();
                g.moveTo(bit.x0, bit.y0);
                g.lineTo(bit.x1, bit.y1);
                g.stroke();
            });
            // Yüzeyden kopan kısa tüyler
            for (var h = 0; h < length * (options.fluff || 0.5); h++) {
                var root = points[Math.floor(random() * points.length)], side = random() < 0.5 ? -1 : 1, out = radius + 0.3 + random() * random() * 1.9, lean = (random() - 0.5) * 3;
                g.globalAlpha = 0.25 + random() * 0.3;
                g.strokeStyle = shade(0.5 + random() * 0.4);
                g.lineWidth = 0.16 + random() * 0.12;
                g.beginPath();
                g.moveTo(root.x + root.nx * side * radius * 0.8, root.y + root.ny * side * radius * 0.8);
                g.quadraticCurveTo(root.x + root.nx * side * out, root.y + root.ny * side * out, root.x + root.nx * side * out - root.ny * lean, root.y + root.ny * side * out + root.nx * lean);
                g.stroke();
                g.globalAlpha = 1;
            }
        }

        return { shade: shade, random: random, reseed: reseed, rope: rope };
    }

    // Tığ: çelik uç ve boyun, lacivert yumuşak sap. Ucu solda, (6, 8) noktasında.
    function hook(length, detail) {
        var g = sheet(length + 12, 16, detail);
        g.translate(6, 8);
        var steel = g.createLinearGradient(0, -2.1, 0, 2.1);
        [[0, '#8C93A3'], [0.22, '#F4F6FA'], [0.45, '#C3C9D5'], [0.8, '#7C8496'], [1, '#596177']].forEach(function (stop) { steel.addColorStop(stop[0], stop[1]); });
        g.fillStyle = steel;
        g.beginPath();
        g.moveTo(0, 0.1);
        g.quadraticCurveTo(0.5, -1.75, 3.2, -1.95);
        g.lineTo(46, -2);
        g.lineTo(46, 2);
        g.lineTo(11.5, 1.95);
        g.quadraticCurveTo(8.4, 1.6, 6.9, 0.1);     // boyun
        g.quadraticCurveTo(6, -0.5, 5.6, 0.7);      // ipin oturduğu çentik
        g.quadraticCurveTo(4.9, 2.1, 2.9, 1.9);     // kanca
        g.quadraticCurveTo(0.5, 1.7, 0, 0.1);
        g.fill();
        g.strokeStyle = 'rgba(52,60,82,0.55)';
        g.lineWidth = 0.3;
        g.stroke();

        var grip = g.createLinearGradient(0, -3.2, 0, 3.2);
        [[0, '#3A4869'], [0.25, '#5A6A90'], [0.5, '#2A3756'], [1, '#151D33']].forEach(function (stop) { grip.addColorStop(stop[0], stop[1]); });
        g.fillStyle = grip;
        g.beginPath();
        g.moveTo(37, -2.1);
        g.quadraticCurveTo(40, -3.3, 46, -3.1);
        g.lineTo(length - 3, -2.7);
        g.quadraticCurveTo(length, -2.5, length, 0);
        g.quadraticCurveTo(length, 2.5, length - 3, 2.7);
        g.lineTo(46, 3.1);
        g.quadraticCurveTo(40, 3.3, 37, 2.1);
        g.quadraticCurveTo(36.2, 0, 37, -2.1);
        g.fill();
        return g.canvas;
    }

    window.csYarn = { ROSE: ROSE, wool: wool, sheet: sheet, loop: loop, ball: ball, hook: hook, smooth: smooth };
}());
