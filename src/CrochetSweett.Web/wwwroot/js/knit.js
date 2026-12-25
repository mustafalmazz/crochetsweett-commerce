// Sipariş takibindeki atkı (Views/Orders/_KnitProgress.cshtml): ana sayfadaki yünle örülmüş kumaş, çelik tığ, ip ve yumak.
// Bir kez çizilir; örülme hareketi CSS'tedir (site.css, .knit.is-yarn). Betik çalışmazsa sayfadaki düz çizim kalır.
(function () {
    'use strict';

    var knits = Array.prototype.slice.call(document.querySelectorAll('.knit'));
    var yarn = window.csYarn;
    if (knits.length === 0 || !yarn) {
        return;
    }

    var LOOP = 17.5, THICK = 2.05;  // ilmeğin boyu ve ipin yarıçapı
    var PITCH = 10, WALE = 11;      // ilmekler ve sıralar arası (yaklaşık; parçanın boyuna göre ayarlanır)
    var ROOM = 12;                  // kumaşın çevresinde gölge ve tüy payı
    var KINDS = 3;                  // sıralar birbirinin aynısı olmasın diye ilmek çeşidi
    var STRIP = 120, STRIP_H = 10;
    var TONES = [
        yarn.ROSE,
        ['#6B4319', '#83561F', '#9A692A', '#B07D38', '#C29049', '#D1A25D', '#DDB475', '#E7C68F', '#F0D8AE'], // hardal
        ['#2F4436', '#3D5545', '#4C6755', '#5C7965', '#6D8B76', '#7F9C88', '#93AE9B', '#A9C0B0', '#C2D3C6'], // adaçayı
        ['#172039', '#212C4A', '#2D3A5C', '#3A496E', '#495980', '#5B6B92', '#7080A5', '#8A98B8', '#AAB5CD']  // lacivert
    ];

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

    // Bir rengin ilmek dokusu: her çeşit alt alta.
    function stitches(wool, wale, detail) {
        var cell = wale + 8, g = yarn.sheet(LOOP + 12, cell * KINDS, detail);
        for (var kind = 0; kind < KINDS; kind++) {
            var path = yarn.loop(LOOP, THICK, wale / 2 - THICK - 0.45 + (wool.random() - 0.5) * 0.3);
            g.save();
            g.translate(4, (kind + 0.5) * cell);
            g.save();
            g.shadowColor = 'rgba(20,10,20,0.6)';
            g.shadowBlur = 2 * detail;
            g.shadowOffsetX = 0.3 * detail;
            g.shadowOffsetY = 0.7 * detail;
            g.strokeStyle = wool.shade(0.1);
            g.lineWidth = THICK * 1.9;
            g.beginPath();
            for (var s = 0; s <= 60; s++) { var q = path(s / 60); g.lineTo(q.x, q.y); }
            g.stroke();
            g.restore();
            wool.rope(g, path, 40, THICK, { pitch: 7.4, phase: wool.random() * 6.28, fluff: 0.3, light: shadeAtBase });
            g.restore();
        }
        return { image: g.canvas, cell: cell };
    }

    // İlmeğin dibi, içinden çıktığı ilmeğin gölgesinde kalır.
    function shadeAtBase(t) {
        var u = 1 - Math.abs(t - 0.5) * 2;
        return u < 0.34 ? (u - 0.34) * 0.95 + 0.06 : 0.06;
    }

    function fabric(step, index, wool, last, joined, scale, detail) {
        var patch = step.querySelector('.knit__patch'), holder = step.querySelector('.knit__wool');
        var width = patch.clientWidth, height = patch.clientHeight;
        var full = Math.max(4, Math.round(width / PITCH)), pitch = width / full;
        var count = step.classList.contains('is-part') ? Math.round(full * 0.62) : full;
        if (last && count === full) {
            pitch = (width - LOOP) / (full - 1); // atkının ucu sayfa kenarını aşmasın
        }
        var wales = Math.max(3, Math.round(height / WALE)), wale = height / wales, look = stitches(wool, wale, detail);
        var reach = (count - 1) * pitch + LOOP;
        step.style.setProperty('--knit-edge', count * pitch + 'px');

        var c = canvas(reach + ROOM * 2, height + ROOM * 2, scale, 'knit__fabric'), g = c.getContext('2d');
        g.scale(scale, scale);
        g.translate(ROOM, ROOM);

        // Zemine düşen yumuşak gölge ve ilmeklerin arasından görünen koyu iç
        g.save();
        g.shadowColor = 'rgba(58,32,48,0.3)';
        g.shadowBlur = 6 * scale;
        g.shadowOffsetY = 3 * scale;
        g.fillStyle = wool.shade(0.06);
        // Yeni renk, önceki rengin son ilmeklerinin içinden çıkar: koyu iç onların üstünü örtmesin.
        var inner = index === 0 ? 2 : LOOP - pitch + 1;
        g.fillRect(inner, 2.5, reach - inner - (joined ? 1.5 : THICK * 2), height - 5);
        g.restore();

        for (var i = 0; i < count; i++) {
            for (var w = 0; w < wales; w++) {
                var n = i * 5 + w * 3, x = i * pitch, y = (w + 0.5) * wale;
                g.save();
                g.translate(x + Math.sin(n * 2.3) * 0.35, y + Math.sin(i * 0.8 + index) * 0.35 + Math.sin(n * 5.1) * 0.25);
                g.rotate(Math.sin(n * 12.9) * 0.035);
                g.drawImage(look.image, 0, (n + w) % KINDS * look.cell * detail, look.image.width, look.cell * detail, -4, -look.cell / 2, look.image.width / detail, look.cell);
                g.restore();
            }
        }
        if (index === 0) { // başlangıç kenarı: ilk sıranın ipi
            wool.rope(g, function (t) { return { x: 2.4 + Math.sin(t * wales * Math.PI * 2) * 0.7, y: 1.5 + t * (height - 3) }; }, height, THICK, { pitch: 7.4, fluff: 0.5 });
        }
        // Işık üstten: kumaş hafif kabarık dursun
        var light = g.createLinearGradient(0, 0, 0, height);
        [[0, 'rgba(255,248,240,0.12)'], [0.4, 'rgba(255,248,240,0)'], [0.65, 'rgba(30,14,26,0)'], [1, 'rgba(30,14,26,0.2)']].forEach(function (stop) { light.addColorStop(stop[0], stop[1]); });
        g.globalCompositeOperation = 'source-atop';
        g.fillStyle = light;
        g.fillRect(-ROOM, -2, reach + ROOM * 2, height + 4);
        put(holder, c, -ROOM, -ROOM);
        return { x: patch.offsetLeft + count * pitch, wool: wool };
    }

    // Tığdan yumağa giden gevşek ip. Kumaşın altında baştan beri uzanır: örülürken tığ ipin üstünde ilerler.
    function thread(root, wool, from, to, middle, low, scale, detail) {
        var strip = yarn.sheet(STRIP, STRIP_H, detail);
        wool.rope(strip, function (t) { return { x: t * (STRIP + 12) - 6, y: STRIP_H / 2 }; }, STRIP + 12, 1.75, { pitch: 6.4, fluff: 0.6 });
        var width = to - from, before = from - 6, height = low + 22, c = canvas(width + before, height, scale, 'knit__thread'), g = c.getContext('2d'), slice = 1 / scale;
        g.scale(scale, scale);
        g.translate(before, 0);
        function level(x) {
            var t = Math.max(0, x / width), wave = Math.sin(Math.PI * Math.min(1, t * 1.6)) + Math.sin(Math.PI * t);
            return middle + (low - middle) * yarn.smooth(t * 1.5) + Math.sin(x / 17) * 1.1 * wave + Math.sin(x / 39 + 1) * 1.5 * wave;
        }
        g.strokeStyle = 'rgba(58,32,48,0.1)';
        g.lineWidth = 3.4;
        g.beginPath();
        for (var x = -before; x <= width; x += 4) { g.lineTo(x, level(x) + 2.6); }
        g.stroke();
        for (x = -before; x < width; x += slice) {
            g.drawImage(strip.canvas, (x + before) % (STRIP - 2) * detail, 0, slice * detail, strip.canvas.height, x, level(x) - STRIP_H / 2, slice, STRIP_H);
        }
        put(root, c, 6, 0);
    }

    function draw(root) {
        var steps = Array.prototype.slice.call(root.querySelectorAll('.knit__step'));
        var scale = Math.min(window.devicePixelRatio || 1, 3), detail = Math.min(5, scale * 1.6);
        Array.prototype.forEach.call(root.querySelectorAll('canvas'), function (old) { old.remove(); });
        root.classList.add('is-yarn');

        var patch = steps[0].querySelector('.knit__patch'), height = patch.clientHeight, top = patch.offsetTop, edge = null;
        steps.forEach(function (step, i) {
            if (step.querySelector('.knit__wool')) {
                edge = fabric(step, i, yarn.wool(TONES[i]), i === steps.length - 1, Boolean(steps[i + 1] && steps[i + 1].querySelector('.knit__wool')), scale, detail);
            }
        });

        var tool = root.querySelector('.knit__hook');
        if (!tool) {
            return; // teslim edildi: atkı bitti
        }
        var wool = edge ? edge.wool : yarn.wool(TONES[0]), start = edge ? edge.x : 6, small = height < 50;
        var radius = small ? 16 : 21, right = steps[steps.length - 1].offsetLeft + steps[steps.length - 1].offsetWidth;
        var ball = yarn.ball(wool, radius, detail), size = ball.width / detail, ballTop = top + height - radius * 2 + 2;
        thread(root, wool, start + 3, right - radius * 2 + 5, top + height / 2 + 1.5, ballTop + radius * 1.35, scale, detail);

        var shade = canvas(radius * 2.6, 12, scale, 'knit__thread'), g = shade.getContext('2d');
        g.scale(scale, scale);
        g.filter = 'blur(2.5px)';
        g.fillStyle = 'rgba(58,32,48,0.28)';
        g.beginPath();
        g.ellipse(radius * 1.3, 6, radius * 0.85, 2.6, 0, 0, Math.PI * 2);
        g.fill();
        put(root, shade, right - radius * 2.3, ballTop + radius * 2 - 6);
        ball.className = 'knit__thread';
        ball.style.width = ball.style.height = size + 'px';
        put(root, ball, right - radius * 2 - 4, ballTop - 4);

        var length = small ? 64 : 84, metal = yarn.hook(length, detail);
        metal.className = 'knit__tool' + (tool.classList.contains('knit__hook--start') ? ' knit__tool--start' : '');
        metal.style.width = length + 12 + 'px';
        metal.style.height = '16px';
        tool.parentNode.appendChild(metal);
    }

    var widths = [];
    function refresh() {
        knits.forEach(function (root, i) {
            if (widths[i] !== root.clientWidth) {
                widths[i] = root.clientWidth;
                draw(root);
            }
        });
    }

    refresh();
    window.addEventListener('resize', refresh);
}());
