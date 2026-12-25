// Ortak yün: ana sayfadaki zincir (chain.js), sipariş takibi (knit.js), fiyonk, kargo çubuğu ve boş sepetteki yumak
// (yarn-art.js) aynı ipten çizilir.
// Lifler tek tek çizilip dokuya dönüştürülür; ek kütüphane ve resim dosyası yok.
(function () {
    'use strict';

    var TAU = Math.PI * 2;
    var ROSE = ['#6A3148', '#7C3B54', '#8E4861', '#9F566F', '#AF667E', '#BD788E', '#CA8C9F', '#D7A2B1', '#E4BAC6']; // ponponla aynı yün (pompom.js)
    var MUSTARD = ['#6B4319', '#83561F', '#9A692A', '#B07D38', '#C29049', '#D1A25D', '#DDB475', '#E7C68F', '#F0D8AE'];
    var SAGE = ['#2F4436', '#3D5545', '#4C6755', '#5C7965', '#6D8B76', '#7F9C88', '#93AE9B', '#A9C0B0', '#C2D3C6'];
    var NAVY = ['#172039', '#212C4A', '#2D3A5C', '#3A496E', '#495980', '#5B6B92', '#7080A5', '#8A98B8', '#AAB5CD'];
    var KINDS = 3;                 // kumaşta sıralar birbirinin aynısı olmasın diye ilmek çeşidi
    var STRIP = 120, STRIP_H = 10; // düz ip dokusu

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

    // Sayfaya konacak tuval; boyu CSS pikseliyle verilir.
    function canvas(width, height, scale, name) {
        var c = document.createElement('canvas');
        c.width = Math.round(width * scale);
        c.height = Math.round(height * scale);
        c.style.width = width + 'px';
        c.style.height = height + 'px';
        c.className = name;
        return c;
    }

    function put(parent, child, left, top) {
        child.style.left = left + 'px';
        child.style.top = top + 'px';
        parent.appendChild(child);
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
    // bare: gölgesiz döner; dönen yumakta ışık yerinde kalsın diye ayrı katmanda durur (sphere).
    function ball(wool, radius, detail, bare) {
        var size = radius * 2 + 8, g = sheet(size, size, detail), thick = Math.min(2.1, Math.max(1.5, radius * 0.1));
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
        if (!bare) {
            g.globalCompositeOperation = 'source-atop';
            lit(g, radius, size);
            g.globalCompositeOperation = 'source-over';
        }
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

    function lit(g, radius, size) {
        var light = g.createRadialGradient(-radius * 0.38, -radius * 0.42, radius * 0.1, 0, 0, radius * 1.05);
        [[0, 'rgba(255,246,238,0.26)'], [0.42, 'rgba(255,246,238,0)'], [0.72, 'rgba(38,18,32,0.12)'], [1, 'rgba(38,18,32,0.5)']].forEach(function (stop) { light.addColorStop(stop[0], stop[1]); });
        g.fillStyle = light;
        g.fillRect(-size / 2, -size / 2, size, size);
    }

    // Dönen yumağın üstünde sabit duran ışık.
    function sphere(radius, detail) {
        var size = radius * 2 + 8, g = sheet(size, size, detail);
        g.translate(size / 2, size / 2);
        g.beginPath();
        g.arc(0, 0, radius, 0, TAU);
        g.clip();
        lit(g, radius, size);
        return g.canvas;
    }

    // Yumağın yere düşen gölgesi (ctx.filter Safari'de yok; yumuşaklık renk geçişiyle verilir).
    function ground(radius, scale, name) {
        var width = radius * 2.6, c = canvas(width, 12, scale, name), g = c.getContext('2d');
        g.scale(scale, scale);
        g.translate(width / 2, 6);
        g.scale(width / 12, 1);
        var soft = g.createRadialGradient(0, 0, 0, 0, 0, 6);
        [[0, 'rgba(58,32,48,0.3)'], [0.45, 'rgba(58,32,48,0.2)'], [0.75, 'rgba(58,32,48,0.06)'], [1, 'rgba(58,32,48,0)']].forEach(function (stop) { soft.addColorStop(stop[0], stop[1]); });
        g.fillStyle = soft;
        g.fillRect(-6, -6, 12, 12);
        return c;
    }

    // Bir rengin ilmek dokusu: her çeşit alt alta.
    function stitches(wool, long, thick, wale, detail) {
        var cell = wale + 8, g = sheet(long + 12, cell * KINDS, detail);
        for (var kind = 0; kind < KINDS; kind++) {
            var path = loop(long, thick, wale / 2 - thick - 0.45 + (wool.random() - 0.5) * 0.3);
            g.save();
            g.translate(4, (kind + 0.5) * cell);
            g.save();
            g.shadowColor = 'rgba(20,10,20,0.6)';
            g.shadowBlur = 2 * detail;
            g.shadowOffsetX = 0.3 * detail;
            g.shadowOffsetY = 0.7 * detail;
            g.strokeStyle = wool.shade(0.1);
            g.lineWidth = thick * 1.9;
            g.beginPath();
            for (var s = 0; s <= 60; s++) { var q = path(s / 60); g.lineTo(q.x, q.y); }
            g.stroke();
            g.restore();
            wool.rope(g, path, long * 2.2857, thick, { pitch: thick * 7.4 / 2.05, phase: wool.random() * 6.28, fluff: 0.3, light: shadeAtBase });
            g.restore();
        }
        return { image: g.canvas, cell: cell };
    }

    // İlmeğin dibi, içinden çıktığı ilmeğin gölgesinde kalır.
    function shadeAtBase(t) {
        var u = 1 - Math.abs(t - 0.5) * 2;
        return u < 0.34 ? (u - 0.34) * 0.95 + 0.06 : 0.06;
    }

    // Örülmüş kumaş. o: count ve wales (ilmek ve sıra sayısı), pitch ve wale (aralıkları), long ve thick (ilmeğin boyu, ipin
    // yarıçapı), room (çevrede gölge ve tüy payı), index (0 başlangıç kenarı; diğerleri önceki rengin içinden çıkar),
    // joined (ucuna yeni renk eklenecek mi), scale, detail, name.
    function fabric(wool, o) {
        var height = o.wales * o.wale, look = stitches(wool, o.long, o.thick, o.wale, o.detail), reach = (o.count - 1) * o.pitch + o.long;
        var c = canvas(reach + o.room * 2, height + o.room * 2, o.scale, o.name), g = c.getContext('2d');
        g.scale(o.scale, o.scale);
        g.translate(o.room, o.room);

        // Zemine düşen yumuşak gölge ve ilmeklerin arasından görünen koyu iç
        g.save();
        g.shadowColor = 'rgba(58,32,48,0.3)';
        g.shadowBlur = o.room / 2 * o.scale;
        g.shadowOffsetY = o.room / 4 * o.scale;
        g.fillStyle = wool.shade(0.06);
        // Yeni renk, önceki rengin son ilmeklerinin içinden çıkar: koyu iç onların üstünü örtmesin.
        var inner = o.index === 0 ? 2 : o.long - o.pitch + 1;
        g.fillRect(inner, 2.5, reach - inner - (o.joined ? 1.5 : o.thick * 2), height - 5);
        g.restore();

        for (var i = 0; i < o.count; i++) {
            for (var w = 0; w < o.wales; w++) {
                var n = i * 5 + w * 3, x = i * o.pitch, y = (w + 0.5) * o.wale;
                g.save();
                g.translate(x + Math.sin(n * 2.3) * 0.35, y + Math.sin(i * 0.8 + o.index) * 0.35 + Math.sin(n * 5.1) * 0.25);
                g.rotate(Math.sin(n * 12.9) * 0.035);
                g.drawImage(look.image, 0, (n + w) % KINDS * look.cell * o.detail, look.image.width, look.cell * o.detail, -4, -look.cell / 2, look.image.width / o.detail, look.cell);
                g.restore();
            }
        }
        if (o.index === 0) { // başlangıç kenarı: ilk sıranın ipi
            wool.rope(g, function (t) { return { x: 2.4 + Math.sin(t * o.wales * TAU) * 0.7, y: 1.5 + t * (height - 3) }; }, height, o.thick, { pitch: o.thick * 7.4 / 2.05, fluff: 0.5 });
        }
        // Işık üstten: kumaş hafif kabarık dursun
        var light = g.createLinearGradient(0, 0, 0, height);
        [[0, 'rgba(255,248,240,0.12)'], [0.4, 'rgba(255,248,240,0)'], [0.65, 'rgba(30,14,26,0)'], [1, 'rgba(30,14,26,0.2)']].forEach(function (stop) { light.addColorStop(stop[0], stop[1]); });
        g.globalCompositeOperation = 'source-atop';
        g.fillStyle = light;
        g.fillRect(-o.room, -2, reach + o.room * 2, height + 4);
        return c;
    }

    // Yatay uzanan ip: level(x) her noktadaki yüksekliktir. from negatif olabilir (ör. kumaşın altında kalan kısım).
    // drop: gölgenin ipten uzaklığı (yarıçapın katı); yerde yatan ipte küçüktür.
    function thread(wool, o) {
        var strip = sheet(STRIP, STRIP_H, o.detail);
        wool.rope(strip, function (t) { return { x: t * (STRIP + 12) - 6, y: STRIP_H / 2 }; }, STRIP + 12, o.thick, { pitch: o.thick * 6.4 / 1.75, fluff: 0.6 });
        var c = canvas(o.to - o.from, o.height, o.scale, o.name), g = c.getContext('2d'), slice = 1 / o.scale;
        g.scale(o.scale, o.scale);
        g.translate(-o.from, 0);
        g.strokeStyle = 'rgba(58,32,48,0.1)';
        g.lineWidth = o.thick * 1.943;
        g.beginPath();
        for (var x = o.from; x <= o.to; x += 4) { g.lineTo(x, o.level(x) + o.thick * (o.drop || 1.486)); }
        g.stroke();
        for (x = o.from; x < o.to; x += slice) {
            g.drawImage(strip.canvas, (x - o.from) % (STRIP - 2) * o.detail, 0, slice * o.detail, strip.canvas.height, x, o.level(x) - STRIP_H / 2, slice, STRIP_H);
        }
        return c;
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

    window.csYarn = {
        ROSE: ROSE, MUSTARD: MUSTARD, SAGE: SAGE, NAVY: NAVY,
        wool: wool, sheet: sheet, canvas: canvas, put: put, smooth: smooth,
        loop: loop, fabric: fabric, thread: thread, ball: ball, sphere: sphere, ground: ground, hook: hook
    };
}());
