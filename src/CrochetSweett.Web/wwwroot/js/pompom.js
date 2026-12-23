// Ana sayfadaki sarkan ip ve ponpon (Views/Home/_Pompom.cshtml).
// İp: boyu sabit küçük parçalardan oluşan zincir (Verlet), ucunda ağır ponpon. Çekilince ip esnemez, yukarıdan biraz daha ip gelir;
// bırakınca geri sarılır ve ponpon sarkaç gibi sallanıp durur. Çizim tuvalde: iki katlı bükülmüş yün ve üç boyutlu dizilmiş yün telleri.
// Her şey durunca çizim döngüsü de durur (pil). Dokunma sadece ponponun üstünde yakalanır; sayfayı kaydırma etkilenmez.
// Hareketi azaltmayı seçen kullanıcıda ponpon sallanmadan yerinde durur ama dokununca ürün yine çıkar.
(function () {
    'use strict';

    var root = document.querySelector('[data-pompom]');
    if (!root) {
        return;
    }

    var ball = root.querySelector('[data-pompom-ball]');
    var canvas = root.querySelector('[data-pompom-canvas]');
    var ctx = canvas && canvas.getContext && canvas.getContext('2d');
    var hint = root.querySelector('[data-pompom-hint]');
    var card = root.querySelector('[data-pompom-card]');
    var live = root.querySelector('[data-pompom-live]');
    var items = Array.prototype.slice.call(root.querySelectorAll('[data-pompom-item]'));
    if (!ball || !ctx || !card || items.length === 0) {
        return;
    }

    var still = window.matchMedia('(prefers-reduced-motion: reduce)');
    var TAU = Math.PI * 2;
    var RADIUS = 18;        // ponponun yarıçapı (px)
    var LINKS = 16;         // ipin parça sayısı
    var TOP = -8;           // ipin asıldığı yer: üst barın biraz arkası
    var STEP = 1 / 240;     // benzetim adımı (sn); ekran hızından bağımsız
    var GRAVITY = 2300;
    var MAX_PULL = 120;     // en fazla bu kadar ip gelir
    var TRIGGER = 34;       // bu kadar çekilip bırakılırsa ürün çıkar
    var SEEN = 'cs_pompom'; // ipi bir kez çekene "İpi çekin" yazısı bir daha gösterilmez

    // ---- Durum

    var rest = 0;           // ponponun dinlenme yüksekliği (CSS'teki --pompom-length)
    var feed = 0;           // yukarıdan fazladan gelen ip
    var px = [], py = [], ox = [], oy = [];
    var roll = 0, rollV = 0;            // ponponun yana yatması
    var spin = 0, spinV = 0;            // ipin bükümüyle kendi çevresinde dönmesi
    var lag = [{ x: 0, y: 0, vx: 0, vy: 0, k: 380, c: 9 }, { x: 0, y: 0, vx: 0, vy: 0, k: 640, c: 13 }]; // tellerin geriden gelmesi
    var puff = 1;                       // bırakmaya hazırken ponpon biraz kabarır
    var lastVx = 0, lastVy = 0;
    var frame = 0, last = 0, debt = 0, calm = 0;
    var drag = null;
    var tug = 0;                        // dokunma/klavye: ip kendi kendine çekilir (kalan süre)
    var moved = false;
    var current = -1;
    var hintText = hint.textContent;
    var box = { left: 0, width: 0, height: 0, scale: 1 };

    // ---- Yün: her sayfada aynı görünsün diye sabit tohumlu rastgelelik

    var seed = 20261224;
    function random() {
        seed = (seed * 1664525 + 1013904223) % 4294967296;
        return seed / 4294967296;
    }

    // Koyudan açığa gül kurusu tonları.
    var TONES = ['#6A3148', '#7C3B54', '#8E4861', '#9F566F', '#AF667E', '#BD788E', '#CA8C9F', '#D7A2B1', '#E4BAC6'];
    var strands = [];
    (function () {
        var count = 640;
        for (var i = 0; i < count; i++) {
            var v = 1 - 2 * (i + 0.5) / count;
            var around = i * 2.399963 + random() * 0.35;
            var flat = Math.sqrt(1 - v * v);
            strands.push({
                x: Math.cos(around) * flat, y: v, z: Math.sin(around) * flat,
                length: 0.9 + random() * 0.16,
                tx: (random() - 0.5) * 0.3, ty: (random() - 0.5) * 0.3, // teller tam ışınsal değil: karışık durur
                soft: 0.55 + random() * 0.6,
                tone: (random() - 0.5) * 0.26,
                group: i % 2,
            });
        }
    }());
    var fluff = [];
    for (var f = 0; f < 64; f++) {
        fluff.push({ a: random() * TAU, from: 0.8 + random() * 0.15, to: 1.08 + random() * 0.16, bend: (random() - 0.5) * 0.5, soft: 0.8 + random() * 0.6 });
    }
    var hairs = [];
    for (var h = 0; h < 90; h++) {
        hairs.push({ side: random() < 0.5 ? -1 : 1, out: 1.2 + random() * 1.7, along: (random() - 0.5) * 4.4 });
    }

    // ---- Benzetim

    function ropeLength() {
        return rest - TOP + feed;
    }

    function place(y) {
        for (var i = 0; i <= LINKS; i++) {
            px[i] = ox[i] = 0;
            py[i] = oy[i] = TOP + (y - TOP) * i / LINKS;
        }
    }

    function kick(vx, vy) {
        for (var i = 1; i <= LINKS; i++) {
            var share = i / LINKS;
            ox[i] -= vx * STEP * share;
            oy[i] -= vy * STEP * share;
        }
    }

    function advance() {
        var i, dx, dy, d, w0, w1, move;
        var end = LINKS;

        // Yukarıdan gelen ip: çekerken gerektiği kadar, bırakınca yumuşakça geri.
        var want = 0;
        if (drag) {
            want = Math.max(0, Math.hypot(drag.x, drag.y - TOP) - (rest - TOP));
            feed += (want - feed) * 0.2;
        } else if (tug > 0) {
            tug -= STEP;
            feed += (TRIGGER + 14 - feed) * 0.05;
        } else {
            feed -= Math.min(feed * 11, 620) * STEP;
            if (feed < 0.05) { feed = 0; }
        }

        for (i = 1; i <= end; i++) {
            var keep = 1 - (i === end ? 1.9 : 3.2) * STEP;
            var nx = px[i] + (px[i] - ox[i]) * keep;
            var ny = py[i] + (py[i] - oy[i]) * keep + GRAVITY * STEP * STEP;
            ox[i] = px[i]; oy[i] = py[i];
            px[i] = nx; py[i] = ny;
        }
        if (drag) {
            px[end] = ox[end] + (drag.x - ox[end]) * 0.16;
            py[end] = oy[end] + (drag.y - oy[end]) * 0.16;
        }

        var length = ropeLength();
        var link = length / LINKS;
        for (var pass = 0; pass < 8; pass++) {
            // Yün ipin hafif sertliği: keskin kırılmaz, yumuşak kıvrılır.
            for (i = 1; i < end; i++) {
                px[i] += ((px[i - 1] + px[i + 1]) / 2 - px[i]) * 0.035;
                py[i] += ((py[i - 1] + py[i + 1]) / 2 - py[i]) * 0.035;
            }
            for (i = end; i > 0; i--) {
                dx = px[i] - px[i - 1]; dy = py[i] - py[i - 1];
                d = Math.sqrt(dx * dx + dy * dy) || 0.001;
                w0 = i === 1 ? 0 : 1;
                w1 = i === end ? (drag ? 0 : 0.05) : 1;
                if (w0 + w1 === 0) { continue; }
                move = (d - link) / d / (w0 + w1);
                px[i - 1] += dx * move * w0; py[i - 1] += dy * move * w0;
                px[i] -= dx * move * w1; py[i] -= dy * move * w1;
            }
        }
        // Ağır uç zinciri uzatamaz: ponpon hiçbir zaman ipin boyundan uzağa gidemez.
        dx = px[end]; dy = py[end] - TOP;
        d = Math.sqrt(dx * dx + dy * dy);
        if (!drag && d > length) {
            px[end] = dx * length / d;
            py[end] = TOP + dy * length / d;
        }

        // Ponpon ipin ucuna göre yatar, bükümle döner, telleri ivmenin gerisinde kalır.
        var lean = Math.atan2(-(px[end] - px[end - 3]), Math.max(4, py[end] - py[end - 3]));
        rollV += ((lean - roll) * 170 - rollV * 9) * STEP;
        roll += rollV * STEP;
        spinV += (-spin * 7 - spinV * 1.3) * STEP;
        spin += spinV * STEP;
        var vx = (px[end] - ox[end]) / STEP, vy = (py[end] - oy[end]) / STEP;
        var ax = clamp((vx - lastVx) / STEP, 9000), ay = clamp((vy - lastVy) / STEP, 9000);
        lastVx = vx; lastVy = vy;
        lag.forEach(function (l) {
            l.vx += (-l.k * l.x - l.c * l.vx - ax * 0.42 - vx * 1.6) * STEP;
            l.vy += (-l.k * l.y - l.c * l.vy - ay * 0.42 - vy * 1.6) * STEP;
            l.x = clamp(l.x + l.vx * STEP, RADIUS * 0.42);
            l.y = clamp(l.y + l.vy * STEP, RADIUS * 0.42);
        });
        puff += ((root.classList.contains('is-ready') ? 1.1 : 1) - puff) * 0.05;
    }

    function clamp(value, limit) {
        return Math.max(-limit, Math.min(limit, value));
    }

    function step(now) {
        debt += Math.min(0.05, (now - last) / 1000);
        last = now;
        while (debt >= STEP) {
            advance();
            debt -= STEP;
        }
        draw();
        var energy = Math.abs(lastVx) + Math.abs(lastVy) + Math.abs(px[LINKS]) * 4 + Math.abs(spinV) * 6 + Math.abs(spin) * 6 + Math.abs(lag[0].vx) + Math.abs(lag[0].vy) + feed;
        calm = !drag && tug <= 0 && energy < 3 ? calm + 1 : 0;
        if (calm > 12 || (!drag && window.scrollY > 900)) {
            frame = 0;
            return;
        }
        frame = window.requestAnimationFrame(step);
    }

    function wake() {
        calm = 0;
        if (still.matches) {
            settle();
        } else if (!frame) {
            last = performance.now();
            debt = 0;
            frame = window.requestAnimationFrame(step);
        }
    }

    // Hareketsiz çizim: ponpon parmağın olduğu yerde ya da dinlenme noktasında.
    function settle() {
        feed = 0;
        place(rest);
        if (drag) {
            for (var i = 0; i <= LINKS; i++) {
                px[i] = drag.x * i / LINKS;
                py[i] = TOP + (drag.y - TOP) * i / LINKS;
            }
        }
        draw();
    }

    // ---- Çizim

    function measure() {
        rest = parseFloat(getComputedStyle(root).getPropertyValue('--pompom-length')) || 90;
        var reach = MAX_PULL + 60;
        var anchor = root.getBoundingClientRect().left;
        // Tuval ekranın sağına taşmasın (yatay kaydırma çıkmasın).
        var right = Math.min(reach, Math.max(40, document.documentElement.clientWidth - anchor));
        box.left = Math.min(reach, Math.max(40, anchor));
        box.width = Math.floor(box.left + right);
        box.height = rest + MAX_PULL + 60;
        box.scale = Math.min(3, window.devicePixelRatio || 1);
        canvas.width = Math.round(box.width * box.scale);
        canvas.height = Math.round(box.height * box.scale);
        canvas.style.width = box.width + 'px';
        canvas.style.height = box.height + 'px';
        canvas.style.left = -box.left + 'px';
    }

    // İpin yumuşak eğrisi (Catmull-Rom), ponpondan yukarı doğru ~1,5 px aralıkla: nokta, dik yön, ponpona uzaklık.
    function trace() {
        var out = [];
        var along = 0, beforeX = px[LINKS], beforeY = py[LINKS];
        for (var i = LINKS; i > 0; i--) {
            var a = Math.min(LINKS, i + 1), d = Math.max(0, i - 2);
            var parts = Math.max(2, Math.ceil(Math.hypot(px[i] - px[i - 1], py[i] - py[i - 1]) / 1.5));
            for (var j = 0; j < parts; j++) {
                var t = j / parts;
                var x = spline(px[a], px[i], px[i - 1], px[d], t);
                var y = spline(py[a], py[i], py[i - 1], py[d], t);
                along += Math.hypot(x - beforeX, y - beforeY);
                out.push({ x: x, y: y, s: along, nx: 0, ny: 0 });
                beforeX = x; beforeY = y;
            }
        }
        for (var k = 0; k < out.length; k++) {
            var p = out[Math.max(0, k - 1)], n = out[Math.min(out.length - 1, k + 1)];
            var tx = n.x - p.x, ty = n.y - p.y, size = Math.hypot(tx, ty) || 1;
            out[k].nx = -ty / size; out[k].ny = tx / size;
        }
        return out;
    }

    function spline(a, b, c, d, t) {
        return 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    }

    function stroke(color, width) {
        ctx.strokeStyle = color;
        ctx.lineWidth = width;
        ctx.stroke();
    }

    function line(path, dx, dy) {
        ctx.beginPath();
        path.forEach(function (p, i) { ctx[i ? 'lineTo' : 'moveTo'](p.x + dx, p.y + dy); });
    }

    function drawYarn(path) {
        // Yumuşak gölge (bulanıklık yerine üst üste ince saydam çizgiler: telefonda hızlı).
        [[8, 0.018], [6.5, 0.02], [5, 0.025], [3.5, 0.03], [2, 0.03]].forEach(function (layer) {
            line(path, 5, 5);
            stroke('rgba(31,42,68,' + layer[1] + ')', layer[0]);
        });
        line(path, 0, 0);
        stroke(TONES[1], 2.8);

        // İki kat birbirine dolanır; öndeki kat görünür. Büküm ponpona bağlı: ip gelirken desen de kayar.
        var plies = [[], []];
        path.forEach(function (p) {
            for (var k = 0; k < 2; k++) {
                var turn = p.s * TAU / 9.5 + k * Math.PI + spin * 0.6;
                plies[k].push(Math.cos(turn) > -0.25 ? { x: p.x + p.nx * Math.sin(turn) * 0.95, y: p.y + p.ny * Math.sin(turn) * 0.95 } : null);
            }
        });
        [[TONES[2], 2, 0], [TONES[4], 1.45, 0], [TONES[6], 0.7, -0.3], [TONES[8], 0.25, -0.45]].forEach(function (layer) {
            ctx.beginPath();
            plies.forEach(function (ply) {
                var pen = false;
                ply.forEach(function (p) {
                    if (p) { ctx[pen ? 'lineTo' : 'moveTo'](p.x + layer[2], p.y); }
                    pen = !!p;
                });
            });
            stroke(layer[0], layer[1]);
        });

        // Yünün ince tüyleri
        ctx.beginPath();
        var next = 0;
        path.forEach(function (p) {
            var hair = hairs[next];
            if (hair && p.s >= RADIUS + next * 3.1) {
                next++;
                ctx.moveTo(p.x + p.nx * hair.side, p.y + p.ny * hair.side);
                ctx.quadraticCurveTo(
                    p.x + p.nx * hair.side * (1 + hair.out), p.y + p.ny * hair.side * (1 + hair.out),
                    p.x + p.nx * hair.side * (1 + hair.out) - p.ny * hair.along, p.y + p.ny * hair.side * (1 + hair.out) + p.nx * hair.along);
            }
        });
        stroke('rgba(189,120,142,0.5)', 0.4);
    }

    var LAYERS = 9;

    function drawBall(cx, cy) {
        var r = RADIUS * puff;
        var shade = ctx.createRadialGradient(cx + 6, cy + 9, r * 0.35, cx + 6, cy + 9, r * 1.5);
        shade.addColorStop(0, 'rgba(31,42,68,0.26)');
        shade.addColorStop(0.55, 'rgba(31,42,68,0.12)');
        shade.addColorStop(1, 'rgba(31,42,68,0)');
        ctx.fillStyle = shade;
        ctx.beginPath();
        ctx.arc(cx + 6, cy + 9, r * 1.5, 0, TAU);
        ctx.fill();

        var cosS = Math.cos(spin), sinS = Math.sin(spin), cosR = Math.cos(roll), sinR = Math.sin(roll);

        // Kenardaki incecik tüyler
        ctx.beginPath();
        fluff.forEach(function (hair) {
            var a = hair.a + roll + spin * 0.2;
            var lx = lag[0].x * hair.soft, ly = lag[0].y * hair.soft + r * 0.04;
            ctx.moveTo(cx + Math.cos(a) * r * hair.from, cy + Math.sin(a) * r * hair.from);
            ctx.quadraticCurveTo(cx + Math.cos(a) * r + lx * 0.6, cy + Math.sin(a) * r + ly * 0.6,
                cx + Math.cos(a + hair.bend * 0.3) * r * hair.to + lx, cy + Math.sin(a + hair.bend * 0.3) * r * hair.to + ly);
        });
        stroke('rgba(202,140,159,0.5)', 0.4);

        ctx.fillStyle = TONES[1];
        ctx.beginPath();
        ctx.arc(cx, cy, r * 0.8, 0, TAU);
        ctx.fill();

        // Teller arkadan öne katman katman; her katmanda önce koyu kenarlar, sonra ışığa göre renk.
        var layers = [];
        for (var n = 0; n < LAYERS; n++) { layers.push([]); }
        strands.forEach(function (st) {
            var x = st.x * cosS + st.z * sinS;
            var z = st.z * cosS - st.x * sinS;
            if (z < -0.4) {
                return;
            }
            var y = st.y;
            var sx = x * cosR - y * sinR, sy = x * sinR + y * cosR;
            var l = lag[st.group];
            var reach = r * st.length;
            var light = Math.max(0, -0.42 * sx - 0.62 * sy + 0.66 * z);
            layers[Math.min(LAYERS - 1, Math.floor((z + 0.4) / 1.4 * LAYERS))].push({
                x0: cx + sx * r * 0.66, y0: cy + sy * r * 0.66,
                x1: cx + (sx + st.tx * 0.25) * reach * 0.86 + l.x * st.soft * 0.35, y1: cy + (sy + st.ty * 0.25) * reach * 0.86 + l.y * st.soft * 0.35,
                x2: cx + (sx + st.tx * (0.35 + 0.65 * z)) * reach + l.x * st.soft, y2: cy + (sy + st.ty * (0.35 + 0.65 * z)) * reach + l.y * st.soft + r * 0.035,
                tone: Math.max(0, Math.min(TONES.length - 1, Math.round((0.14 + light * 0.72 + st.tone) * (TONES.length - 1)))),
            });
        });
        layers.forEach(function (layer, depth) {
            for (var tone = 0; tone < TONES.length; tone++) {
                var same = layer.filter(function (c) { return c.tone === tone; });
                if (same.length === 0) {
                    continue;
                }
                ctx.beginPath();
                same.forEach(curve);
                stroke(TONES[Math.max(0, tone - (depth < 4 ? 2 : 3))], 1.85);
                ctx.lineWidth = 1.3;
                ctx.strokeStyle = TONES[tone];
                ctx.stroke();
                // Telin ucundaki parlak lif
                ctx.beginPath();
                same.forEach(function (c) { ctx.moveTo((c.x1 + c.x2) / 2 - 0.2, (c.y1 + c.y2) / 2 - 0.25); ctx.lineTo(c.x2 - 0.2, c.y2 - 0.25); });
                stroke(TONES[Math.min(TONES.length - 1, tone + 1)], 0.5);
            }
        });
    }

    function curve(c) {
        ctx.moveTo(c.x0, c.y0);
        ctx.quadraticCurveTo(c.x1, c.y1, c.x2, c.y2);
    }

    function draw() {
        var x = px[LINKS], y = py[LINKS];
        ctx.setTransform(box.scale, 0, 0, box.scale, box.left * box.scale, 0);
        ctx.clearRect(-box.left, 0, box.width, box.height);
        ctx.lineCap = 'round';
        ctx.lineJoin = 'round';
        drawYarn(trace());
        drawBall(x, y);
        ball.style.transform = 'translate(' + x.toFixed(1) + 'px,' + y.toFixed(1) + 'px)';
    }

    // ---- Ürün kartı

    function pick() {
        if (items.length === 1) {
            return 0;
        }
        var next = Math.floor(Math.random() * (items.length - 1));
        return next >= current && current !== -1 ? next + 1 : next;
    }

    function reveal() {
        current = pick();
        items.forEach(function (item, i) { item.hidden = i !== current; });
        card.hidden = false;
        card.classList.remove('is-in');
        void card.offsetWidth; // tekrar çekince kart yeniden sallanarak insin
        card.classList.add('is-in');
        ball.setAttribute('aria-expanded', 'true');
        hint.classList.add('is-used');
        try { window.localStorage.setItem(SEEN, '1'); } catch { /* depolama kapalı olabilir */ }
        live.textContent = root.querySelector('.pompom-card__title').textContent + ': '
            + items[current].querySelector('strong').textContent;
        if (navigator.vibrate && !still.matches && navigator.userActivation && navigator.userActivation.hasBeenActive) {
            navigator.vibrate(12);
        }
    }

    function close(returnFocus) {
        if (card.hidden) {
            return;
        }
        var inside = card.contains(document.activeElement);
        card.hidden = true;
        ball.setAttribute('aria-expanded', 'false');
        live.textContent = '';
        if (returnFocus && inside) {
            ball.focus();
        }
    }

    root.querySelector('[data-pompom-close]').addEventListener('click', function () { close(true); });
    document.addEventListener('keydown', function (event) {
        if (event.key === 'Escape') { close(true); }
    });
    document.addEventListener('pointerdown', function (event) {
        if (!(event.target instanceof Node) || !root.contains(event.target)) { close(false); }
    });

    // ---- Çekme

    function setReady(ready) {
        root.classList.toggle('is-ready', ready);
        hint.textContent = ready ? hint.getAttribute('data-release') : hintText;
    }

    ball.addEventListener('pointerdown', function (event) {
        if (event.button !== 0) {
            return;
        }
        var x = px[LINKS], y = py[LINKS];
        drag = { id: event.pointerId, startX: event.clientX - x, startY: event.clientY - y, x: x, y: y, pull: 0 };
        moved = false;
        tug = 0;
        try { ball.setPointerCapture(event.pointerId); } catch { /* yakalanamazsa pencere dinleyicileri yeter */ }
        root.classList.add('is-dragging');
        wake();
    });

    // Hareket ve bırakma pencerede dinlenir: imleç ponponun üstünden çıksa da çekme sürer.
    window.addEventListener('pointermove', function (event) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        var x = event.clientX - drag.startX;
        var y = event.clientY - drag.startY;
        if (!moved && Math.hypot(x - drag.x, y - drag.y) > 6) {
            moved = true;
        }
        // İpin boyu içinde ponpon parmakla birebir gider; ötesinde çektikçe zorlaşır ve MAX_PULL'u geçmez.
        var length = rest - TOP;
        var distance = Math.hypot(x, y - TOP) || 1;
        var over = Math.max(0, distance - length);
        var allowed = Math.min(distance, length) + MAX_PULL * (1 - Math.exp(-over / MAX_PULL));
        drag.x = x * allowed / distance;
        drag.y = Math.max(RADIUS * 0.6, TOP + (y - TOP) * allowed / distance);
        drag.pull = allowed - length;
        setReady(drag.pull >= TRIGGER);
        wake();
    });

    function release(event, cancelled) {
        if (!drag || event.pointerId !== drag.id) {
            return;
        }
        var enough = !cancelled && drag.pull >= TRIGGER;
        spinV += (drag.x < 0 ? -1 : 1) * (1.5 + Math.max(0, drag.pull) / 22);
        drag = null;
        root.classList.remove('is-dragging');
        setReady(false);
        wake();
        if (enough) {
            reveal();
        }
    }

    window.addEventListener('pointerup', function (event) { release(event, false); });
    window.addEventListener('pointercancel', function (event) { release(event, true); });

    // Dokunma ve klavye (Enter/boşluk): ip kendi kendine çekilir, ürün çıkar. Sürükleme sonrası gelen tıklama sayılmaz.
    ball.addEventListener('click', function (event) {
        if (moved && event.detail !== 0) {
            moved = false;
            return;
        }
        if (still.matches) {
            reveal();
            return;
        }
        tug = 0.2;
        spinV += 2.6;
        kick(36, 160);
        wake();
        window.setTimeout(reveal, 220);
    });

    // ---- Canlılık

    // Fare ponponun yanından geçerken hafifçe iter.
    ball.addEventListener('pointerenter', function (event) {
        if (drag || still.matches || event.pointerType !== 'mouse') {
            return;
        }
        var from = event.clientX - ball.getBoundingClientRect().left - 27;
        kick(from < 0 ? 46 : -46, 0);
        spinV += from < 0 ? 0.9 : -0.9;
        wake();
    });

    // Sayfa kayınca ponpon ağırlığıyla geride kalır.
    var scrollY = window.scrollY;
    window.addEventListener('scroll', function () {
        var delta = window.scrollY - scrollY;
        scrollY = window.scrollY;
        if (drag || still.matches || scrollY > 600) {
            return;
        }
        kick(clamp(delta * 0.9, 34), clamp(-delta * 2.4, 120));
        wake();
    }, { passive: true });

    window.addEventListener('resize', function () {
        measure();
        if (!frame) {
            settle();
        }
        wake();
    });

    var seen = false;
    try { seen = window.localStorage.getItem(SEEN) === '1'; } catch { /* depolama kapalı olabilir */ }
    if (seen) {
        hint.classList.add('is-used');
    } else {
        window.setTimeout(function () { hint.classList.add('is-used'); }, 7000);
    }

    root.hidden = false;
    measure();
    if (still.matches) {
        settle();
        root.classList.add('is-down');
    } else {
        // Açılışta ip toplu durur, üst barın arkasından aşağı düşer.
        place(TOP - RADIUS);
        window.setTimeout(function () {
            kick(26, 0);
            wake();
            root.classList.add('is-down');
        }, 450);
    }
}());
