// Ana sayfadaki ayraçlar: tığla örülen zincir (Views/Home/Index.cshtml, [data-chain]).
// data-chain="live" olan, sayfa kaydıkça örülür: tığ ilmeğin içine girer, ipi yakalar, içinden çeker ve yeni ilmek doğar.
// Yukarı kaydırınca aynı hareket geriye oynar, ilmekler sökülür. Diğer ayraçlar hazır örülmüş durur ve bir kez çizilir.
// Kendi kendine oynamaz: kaydırma bitince eldeki ilmek tamamlanır ve çizim döngüsü durur (pil).
// Hareketi azaltmayı seçen kullanıcı zinciri tamamlanmış görür. Betik çalışmazsa düz dikiş çizgisi kalır (.stitch-line::before).
(function () {
    'use strict';

    var lines = Array.prototype.slice.call(document.querySelectorAll('[data-chain]'));
    if (lines.length === 0) {
        return;
    }

    var still = window.matchMedia('(prefers-reduced-motion: reduce)');
    var TAU = Math.PI * 2;
    var TONES = ['#6A3148', '#7C3B54', '#8E4861', '#9F566F', '#AF667E', '#BD788E', '#CA8C9F', '#D7A2B1', '#E4BAC6']; // ponponla aynı yün (pompom.js)
    var PITCH = 9;          // iki ilmek arası (px)
    var LOOP = 15.5;         // bir ilmeğin boyu; başı bir sonraki ilmeğin altında kalır
    var THICK = 1.65;       // ipin yarıçapı
    var START = 13;         // ilk ilmeğin yeri; öncesinde kısa ip ucu ve düğüm
    var TAIL = 26;          // sonda kalan ip ucu
    var HEIGHT = 60;        // tuvalin boyu
    var BASE = 40;          // zincirin tuvaldeki yüksekliği; üstünde tığın sapına yer kalır
    var HOOK = 84;          // tığın boyu
    var TILT = -0.2;        // tığın eğimi (sapı sağ üstte)
    var CELL_W = 26, CELL_H = 16, KINDS = 5; // ilmek dokusu: hücre eni, boyu, çeşit sayısı
    var STRIP = 120, STRIP_H = 9;            // düz ip dokusu

    var seed = 11;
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

    function smooth(t) {
        t = Math.max(0, Math.min(1, t));
        return t * t * (3 - 2 * t);
    }

    // ---- Dokular: bir kez hazırlanır, her karede yalnızca yerlerine konur.
    var scale = 0, detail = 0, strip = null, loops = null, knot = null, hook = null;

    function sheet(width, height) {
        var c = document.createElement('canvas');
        c.width = Math.ceil(width * detail);
        c.height = Math.ceil(height * detail);
        var g = c.getContext('2d');
        g.scale(detail, detail);
        g.lineCap = 'round';
        g.lineJoin = 'round';
        return g;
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

    // İlmek: dar ucu bir önceki ilmeğin içinden çıkar, iki kolu açılıp sağda yuvarlak bir başta birleşir.
    function loopPath(open) {
        return function (t) {
            var side = t < 0.5 ? -1 : 1, u = 1 - Math.abs(t - 0.5) * 2; // 0 dipte, 1 başta
            var angle = u * Math.PI / 2;
            return { x: Math.sin(angle) * (LOOP - THICK * 2) + THICK, y: side * (0.75 + Math.pow(Math.sin(Math.pow(u, 1.12) * Math.PI), 0.8) * open) * (u > 0.985 ? (1 - u) / 0.015 : 1) };
        };
    }

    function prepare() {
        var wanted = Math.min(window.devicePixelRatio || 1, 3);
        if (scale === wanted) {
            return;
        }
        scale = wanted;
        detail = Math.min(5, scale * 1.6);
        seed = 11;

        strip = sheet(STRIP, STRIP_H);
        rope(strip, function (t) { return { x: t * (STRIP + 12) - 6, y: STRIP_H / 2 }; }, STRIP + 12, THICK, { pitch: 6, fluff: 0.7 });

        loops = sheet(CELL_W, CELL_H * KINDS);
        for (var kind = 0; kind < KINDS; kind++) {
            loops.save();
            loops.translate(4, (kind + 0.5) * CELL_H);
            // Alttaki ilmeğe düşen gölge
            loops.save();
            loops.shadowColor = 'rgba(66,22,42,0.55)';
            loops.shadowBlur = 1.6 * detail;
            loops.shadowOffsetX = 0.3 * detail;
            loops.shadowOffsetY = 0.6 * detail;
            loops.strokeStyle = shade(0.12);
            loops.lineWidth = THICK * 1.9;
            var path = loopPath(1.95 + (random() - 0.5) * 0.25);
            loops.beginPath();
            for (var s = 0; s <= 60; s++) { var q = path(s / 60); if (s) { loops.lineTo(q.x, q.y); } else { loops.moveTo(q.x, q.y); } }
            loops.stroke();
            loops.restore();
            rope(loops, path, 34, THICK, { pitch: 6.5, phase: random() * TAU, fluff: 0.35, light: function (t) { var u = 1 - Math.abs(t - 0.5) * 2; return u < 0.3 ? (u - 0.3) * 0.9 + 0.07 : 0.07; } });
            loops.restore();
        }
        loops = loops.canvas;
        strip = strip.canvas;

        knot = sheet(12, 12);
        knot.translate(6, 6);
        [[-0.5, 0.9], [0.45, -0.8]].forEach(function (turn) {
            knot.save();
            knot.rotate(turn[0]);
            rope(knot, function (t) { var a = (t - 0.5) * 2; return { x: a * 2.6, y: turn[1] + a * a * 1.2 }; }, 7, THICK, { pitch: 6, fluff: 0.8 });
            knot.restore();
        });
        knot = knot.canvas;
        hook = forge();
    }

    // Tığ: çelik uç ve boyun, lacivert yumuşak sap. Ucu solda, (6, 8) noktasında.
    function forge() {
        var g = sheet(HOOK + 12, 16);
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
        g.lineTo(HOOK - 3, -2.7);
        g.quadraticCurveTo(HOOK, -2.5, HOOK, 0);
        g.quadraticCurveTo(HOOK, 2.5, HOOK - 3, 2.7);
        g.lineTo(46, 3.1);
        g.quadraticCurveTo(40, 3.3, 37, 2.1);
        g.quadraticCurveTo(36.2, 0, 37, -2.1);
        g.fill();
        return g.canvas;
    }

    // ---- Bir ayraç
    function Chain(line) {
        var canvas = document.createElement('canvas');
        var ctx = canvas.getContext('2d');
        if (!ctx) {
            return;
        }
        canvas.className = 'stitch-line__canvas';
        line.appendChild(canvas);
        line.classList.add('is-chain');

        var live = line.getAttribute('data-chain') === 'live';
        var width = 0, room = 0, total = 0, density = 0;
        var lane = null;    // yatık ipin hazır resmi: her karede yeniden dizilmesin
        var made = -1;      // örülen ilmek sayısı (kesirli kısmı: süren ilmek)
        var goal = 0, away = 0, calm = 1, frame = 0, before = 0;

        function moving() {
            return live && !still.matches;
        }

        function measure() {
            var box = line.getBoundingClientRect();
            var right = Math.max(0, Math.min(HOOK, document.documentElement.clientWidth - box.right)); // tığ kenardan taşınca sayfa genişlemesin
            if (box.width === width && right === room && density === (window.devicePixelRatio || 1)) {
                return;
            }
            width = box.width;
            room = right;
            density = window.devicePixelRatio || 1;
            prepare();
            total = Math.max(1, Math.floor((width - START - TAIL - LOOP) / PITCH) + 1);
            canvas.width = Math.round((width + room) * scale);
            canvas.height = Math.round(HEIGHT * scale);
            canvas.style.width = width + room + 'px';
            canvas.style.height = HEIGHT + 'px';
            lane = document.createElement('canvas');
            lane.width = canvas.width;
            lane.height = canvas.height;
            var g = lane.getContext('2d');
            g.scale(scale, scale);
            yarn(g, 4, width - 5, slack);
            fray(g, width - 5, slack(width - 5), 1);
            made = -1;
            aim();
        }

        // Çizgi ekrana alttan girince başlar, ekranın ortasını biraz geçince biter.
        function aim() {
            if (moving()) {
                var view = window.innerHeight, box = line.getBoundingClientRect();
                goal = Math.round(Math.max(0, Math.min(1, (view - box.bottom - 12) / (view * 0.5))) * total);
            } else {
                goal = total;
            }
            if (made < 0 || !moving()) {
                made = goal;
                away = goal === total ? 1 : 0;
                draw();
            } else if (goal !== made || away !== (goal === total ? 1 : 0)) {
                wake();
            }
        }

        function wake() {
            if (!frame) {
                before = 0;
                frame = requestAnimationFrame(tick);
            }
        }

        function tick(now) {
            var dt = before ? Math.min(0.05, (now - before) / 1000) : 1 / 60;
            before = now;
            var gap = goal - made, speed = Math.max(3.4, Math.abs(gap) * 5);
            // Hızlı kaydırmada tığ her ilmekte ileri geri titremesin, akıp gitsin.
            var wanted = 1 / (1 + Math.pow(speed / 13, 2));
            calm += (wanted - calm) * Math.min(1, dt * 12);
            made = Math.abs(gap) <= speed * dt ? goal : made + Math.sign(gap) * speed * dt;
            var leave = made === total ? 1 : 0;
            away = Math.abs(leave - away) <= dt * 2.6 ? leave : away + Math.sign(leave - away) * dt * 2.6;
            draw();
            frame = made === goal && away === leave ? 0 : requestAnimationFrame(tick);
        }

        // Zincir cetvelle çizilmiş gibi durmasın: hafif dalga.
        function level(x) {
            return BASE + Math.sin(x / 61) * 0.9 + Math.sin(x / 23 + 1) * 0.35;
        }

        // Henüz örülmemiş ip: yatık, gevşek bir dalga.
        function slack(x) {
            return level(x) + 2 + Math.sin(x / 19) * 1.7 + Math.sin(x / 41 + 2) * 1.6;
        }

        function tail(x) {
            return level(x) + 3.2 * Math.pow(1 - x / START, 2);
        }

        // Kesik ip ucu: lifler hafifçe açılır.
        function fray(g, x, y, side) {
            g.lineCap = 'round';
            for (var i = 0; i < 13; i++) {
                var v = i / 6 - 1, reach = 2.6 + Math.abs(Math.sin(i * 4.7)) * 2.2;
                g.strokeStyle = shade(0.5 - v * 0.2 + Math.sin(i * 7.1) * 0.12);
                g.lineWidth = 0.42;
                g.beginPath();
                g.moveTo(x - side * 0.8, y + v * THICK * 0.8);
                g.quadraticCurveTo(x + side * reach * 0.5, y + v * THICK * 0.9, x + side * reach, y + v * THICK * 1.25 + Math.sin(i * 3.3) * 0.5);
                g.stroke();
            }
        }

        // İp dokusu ince dikey dilimlerle verilen yüksekliğe oturtulur.
        function yarn(g, from, to, height) {
            var step = 1 / scale;
            for (var x = Math.round(from * scale) / scale; x < to; x += step) {
                g.drawImage(strip, x % (STRIP - 2) * detail, 0, step * detail, strip.height, x, height(x) - STRIP_H / 2, step, STRIP_H);
            }
        }

        function stitch(index, stretch, swell) {
            var x = START + index * PITCH, wobble = Math.sin(index * 12.9) * 0.035, kind = (index * 7 + 3) % KINDS;
            ctx.save();
            ctx.translate(x, level(x) + Math.sin(index * 5.3) * 0.22);
            ctx.rotate(wobble);
            ctx.scale(stretch, swell);
            ctx.drawImage(loops, 0, kind * CELL_H * detail, CELL_W * detail, CELL_H * detail, -4, -CELL_H / 2, CELL_W, CELL_H);
            ctx.restore();
        }

        function draw() {
            var done = Math.floor(made), part = made - done;
            var end = START + (done - 1) * PITCH;                   // eldeki son ilmeğin dibi
            var visible = moving() ? 1 - smooth(away) : 0;

            // Bir ilmek: gir (0–0,3), ipi yakala (0,3–0,5), çek (0,5–1).
            var rest = end + LOOP - 7;
            var dip = smooth(part / 0.3) * 4.5, pull = smooth((part - 0.46) / 0.54);
            var tip = rest + (part * PITCH) * (1 - calm) + (pull * (PITCH + 4.5) - dip) * calm;
            var twist = Math.sin(smooth((part - 0.12) / 0.6) * Math.PI) * 0.13 * calm;
            var tipY = level(tip) - 0.2;
            var throat = { x: tip + 6 * Math.cos(TILT), y: tipY + 6 * Math.sin(TILT) + 0.6 };

            ctx.setTransform(1, 0, 0, 1, 0, 0);
            ctx.clearRect(0, 0, canvas.width, canvas.height);
            ctx.setTransform(scale, 0, 0, scale, 0, 0);
            ctx.lineCap = 'round';

            // Yumuşak gölge
            var chainEnd = Math.max(START, end + LOOP);
            ctx.globalAlpha = 1;
            [[11, 0.012], [9, 0.016], [7, 0.02], [5.5, 0.024], [4, 0.028], [2.5, 0.03]].forEach(function (soft) {
                ctx.strokeStyle = 'rgba(58,32,48,' + soft[1] + ')';
                ctx.lineWidth = soft[0];
                ctx.beginPath();
                for (var x = START; x < chainEnd; x += 12) { ctx.lineTo(x + 1.5, level(x) + 4); }
                ctx.lineTo(chainEnd + 1.5, level(chainEnd) + 4);
                ctx.stroke();
            });

            // Örülmemiş ip tığdan (bitince son ilmekten) başlar, sonunda hep aynı ip ucu kalır.
            var from = visible > 0 ? throat.x + 1 : end + LOOP - 3;
            var fromY = visible > 0 ? throat.y + 1.6 : level(from);
            var meet = Math.min(46, Math.max(8, width - from));
            yarn(ctx, from, Math.min(from + meet, width - 5), function (x) {
                var blend = smooth((x - from) / meet);
                return fromY * (1 - blend) + slack(x) * blend + Math.sin(blend * Math.PI) * 2.2;
            });

            var cut = Math.round((from + meet) * scale);
            if (cut < lane.width) {
                ctx.drawImage(lane, cut, 0, lane.width - cut, lane.height, cut / scale, 0, (lane.width - cut) / scale, HEIGHT);
            }

            yarn(ctx, 4, START, tail);
            fray(ctx, 4, tail(4), -1);
            for (var i = 0; i < done; i++) {
                stitch(i, 1, i === done - 1 && visible > 0 ? 1.12 - part * 0.12 : 1);
            }
            ctx.drawImage(knot, START - 6.5, level(START) - 6, 12, 12);

            if (visible <= 0) {
                return;
            }

            // Doğan ilmek: tığın çektiği kadar uzar.
            var grown = (throat.x + 1.6 - (START + done * PITCH)) / LOOP;
            if (part > 0.3 && grown > 0.12) {
                stitch(done, Math.min(1.15, grown), 0.72 + 0.4 * Math.min(1, grown));
            }

            ctx.globalAlpha = visible;
            ctx.translate(tip + away * 16, tipY - away * 5);
            ctx.rotate(TILT + twist);
            // Tığın gölgesi
            [[8, 0.012], [6.5, 0.016], [5, 0.02], [3.5, 0.024], [2, 0.028]].forEach(function (soft) {
                ctx.strokeStyle = 'rgba(40,34,58,' + soft[1] + ')';
                ctx.lineWidth = soft[0];
                ctx.beginPath();
                ctx.moveTo(9, 5);
                ctx.lineTo(HOOK - 2, 9);
                ctx.stroke();
            });
            ctx.drawImage(hook, -6, -8, HOOK + 12, 16);
            // Çentikte tutulan ip: tığın boynuna dolanır.
            var wrap = done === 0 || part > 0.3 || part === 0 ? 1 : 0;
            if (wrap) {
                ctx.translate(6.3, 0);
                ctx.rotate(Math.PI / 2 - 0.35);
                ctx.drawImage(strip, 20 * detail, 0, 5 * detail, strip.height, -2.5, -STRIP_H / 2, 5, STRIP_H);
            }
            ctx.globalAlpha = 1;
        }

        measure();
        window.addEventListener('resize', measure);
        if (live) {
            window.addEventListener('scroll', aim, { passive: true });
            if (still.addEventListener) {
                still.addEventListener('change', aim);
            }
        }
    }

    lines.forEach(function (line) { return new Chain(line); });
}());
