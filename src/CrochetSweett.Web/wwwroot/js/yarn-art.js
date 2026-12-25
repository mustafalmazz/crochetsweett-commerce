// Küçük yün süsler: ödenen siparişteki fiyonk (.yarn-bow), ücretsiz kargo çubuğu (.knit-bar), boş sepetteki yumak (.yarn-roll).
// Hepsi ana sayfadaki yünle çizilir (yarn.js) ve bir kez oynar. Betik çalışmazsa sayfadaki düz SVG çizimler kalır.
// Sepet ve ödeme sayfalarında bu dosyayı yalnızca gerektiğinde site.js yükler; sipariş sayfası kendisi ekler.
(function () {
    'use strict';

    var yarn = window.csYarn;
    if (!yarn || !window.ResizeObserver) {
        return;
    }

    var still = window.matchMedia('(prefers-reduced-motion: reduce)');
    var KINDS = { 'yarn-bow': bow, 'knit-bar': bar, 'yarn-roll': roll };

    function density() {
        var scale = Math.min(window.devicePixelRatio || 1, 3);
        return { scale: scale, detail: Math.min(5, scale * 1.6) };
    }

    // SVG çizimin hareketi başlamışsa yün kaldığı yerden sürdürsün, baştan oynamasın.
    function played(element) {
        var running = element && element.getAnimations ? element.getAnimations()[0] : null;
        return running ? Number(running.currentTime) || 0 : 0;
    }

    // Eğri parçaları (her biri 8 sayı) boyunca eşit hızla ilerleyen yol: ipin bükümü her yerde aynı sıklıkta olsun.
    function along(curves, size) {
        var points = [], far = [0];
        curves.forEach(function (c) {
            for (var i = points.length ? 1 : 0; i <= 60; i++) {
                var t = i / 60, u = 1 - t, a = u * u * u, b = 3 * u * u * t, d = 3 * u * t * t, e = t * t * t;
                points.push({ x: (a * c[0] + b * c[2] + d * c[4] + e * c[6]) * size, y: (a * c[1] + b * c[3] + d * c[5] + e * c[7]) * size });
            }
        });
        for (var n = 1; n < points.length; n++) {
            far.push(far[n - 1] + Math.hypot(points[n].x - points[n - 1].x, points[n].y - points[n - 1].y));
        }
        var length = far[far.length - 1];
        return {
            length: length,
            at: function (t) {
                var want = t * length, low = 0, high = far.length - 1;
                while (high - low > 1) {
                    var mid = (low + high) >> 1;
                    if (far[mid] <= want) { low = mid; } else { high = mid; }
                }
                var mix = (want - far[low]) / (far[high] - far[low] || 1);
                return { x: points[low].x + (points[high].x - points[low].x) * mix, y: points[low].y + (points[high].y - points[low].y) * mix };
            }
        };
    }

    // İpin çözülmüş ucu: birkaç lif açılarak biter.
    function fray(g, wool, path, t, thick) {
        var end = path.at(t), back = path.at(t === 0 ? 0.04 : 0.96), angle = Math.atan2(end.y - back.y, end.x - back.x);
        for (var i = 0; i < 26; i++) {
            var spread = (wool.random() - 0.5) * 1.1, side = (wool.random() - 0.5) * thick * 1.5, long = thick * (0.9 + wool.random() * 1.5);
            var x = end.x - Math.sin(angle) * side, y = end.y + Math.cos(angle) * side;
            g.strokeStyle = wool.shade(0.25 + wool.random() * 0.6);
            g.lineWidth = 0.25 + wool.random() * 0.2;
            g.beginPath();
            g.moveTo(x - Math.cos(angle) * thick * 0.6, y - Math.sin(angle) * thick * 0.6);
            g.quadraticCurveTo(x + Math.cos(angle) * long * 0.5, y + Math.sin(angle) * long * 0.5, x + Math.cos(angle + spread) * long, y + Math.sin(angle + spread) * long);
            g.stroke();
        }
    }

    // ---- Fiyonk: önce uçlar, sonra iki halka çekilir, en son düğüm atılır. Ölçüler 200 × 128'lik alana göredir.
    var TAILS = [[[100, 62, 93, 82, 80, 94, 58, 116]], [[100, 62, 107, 84, 124, 90, 138, 119]]];
    var LOOPS = [
        [[100, 60, 84, 28, 32, 2, 19, 33], [19, 33, 10, 60, 64, 74, 100, 61]],
        [[100, 60, 117, 25, 170, 3, 181, 35], [181, 35, 189, 63, 135, 75, 100, 61]]
    ];
    var ROOM = 12;

    // Boş tuvali ve verilen andaki (sn) hâli çizen işlevi verir.
    function bowArt(width, name) {
        var d = density(), size = width / 200, thick = 1.35 + width * 0.0125, wool = yarn.wool(yarn.ROSE);
        var w = width + ROOM * 2, h = width * 0.64 + ROOM * 2;
        var out = yarn.canvas(w, h, d.scale, name), g = out.getContext('2d');
        var part = yarn.canvas(w, h, d.scale, ''), m = part.getContext('2d');
        g.scale(d.scale, d.scale);

        var ropes = TAILS.concat(LOOPS).map(function (curves, i) {
            var path = along(curves, size), s = yarn.sheet(w, h, d.scale);
            s.translate(ROOM, ROOM);
            wool.rope(s, path.at, path.length, thick, { pitch: thick * 3.6, phase: i * 1.7, fluff: 0.55 });
            if (i < TAILS.length) {
                fray(s, wool, path, 1, thick);
            }
            return { path: path, image: s.canvas, from: i < TAILS.length ? 0.2 : 0.55, time: i < TAILS.length ? 0.45 : 0.7 };
        });

        // Düğüm: ortayı saran üç ip katı
        var knot = yarn.sheet(w, h, d.scale), cx = 100 * size, cy = 61 * size, tall = thick * 2.5;
        knot.translate(ROOM + cx, ROOM + cy);
        knot.rotate(-0.09);
        knot.fillStyle = wool.shade(0.05);
        knot.beginPath();
        knot.ellipse(0, 0, thick * 2.5, tall * 0.95, 0, 0, Math.PI * 2);
        knot.fill();
        [-1, 1, 0].forEach(function (n) {
            var high = tall * (n ? 0.86 : 1);
            wool.rope(knot, function (t) { return { x: n * thick * 1.65 + Math.sin(t * Math.PI) * thick * (0.25 + n * 0.35), y: (t * 2 - 1) * high }; }, high * 2, thick * 0.98, { pitch: thick * 3.6, phase: n * 2 + 1, fluff: 0.7 });
        });

        function lay(image, blur, drop) {
            g.save();
            g.shadowColor = 'rgba(58,24,40,0.42)';
            g.shadowBlur = blur * d.scale;
            g.shadowOffsetY = drop * d.scale;
            g.drawImage(image, 0, 0, w, h);
            g.restore();
        }

        return {
            canvas: out,
            paint: function (time) {
                g.clearRect(0, 0, w, h);
                ropes.forEach(function (rope) {
                    var p = yarn.smooth((time - rope.from) / rope.time);
                    if (p <= 0) {
                        return;
                    }
                    if (p >= 1) {
                        lay(rope.image, 2.4, 1.3);
                        return;
                    }
                    // İpin yalnızca çekilmiş kısmı
                    m.setTransform(1, 0, 0, 1, 0, 0);
                    m.globalCompositeOperation = 'source-over';
                    m.clearRect(0, 0, part.width, part.height);
                    m.setTransform(d.scale, 0, 0, d.scale, ROOM * d.scale, ROOM * d.scale);
                    m.lineWidth = thick * 4;
                    m.lineCap = m.lineJoin = 'round';
                    m.beginPath();
                    for (var i = 0; i <= 40; i++) { var q = rope.path.at(p * i / 40); m.lineTo(q.x, q.y); }
                    m.stroke();
                    m.setTransform(1, 0, 0, 1, 0, 0);
                    m.globalCompositeOperation = 'source-in';
                    m.drawImage(rope.image, 0, 0);
                    lay(part, 2.4, 1.3);
                });
                var tie = Math.max(0, Math.min(1, (time - 1.2) / 0.45));
                if (tie > 0) {
                    var grow = tie < 0.65 ? yarn.smooth(tie / 0.65) * 1.14 : 1.14 - yarn.smooth((tie - 0.65) / 0.35) * 0.14; // sıkılıp oturur
                    g.save();
                    g.translate(ROOM + cx, ROOM + cy);
                    g.scale(grow, grow);
                    g.translate(-ROOM - cx, -ROOM - cy);
                    lay(knot.canvas, 3, 1.2);
                    g.restore();
                }
            }
        };
    }
    var TIED = 1.65; // sn: fiyonk tamam

    function bow(root, first) {
        var passed = played(root.querySelector('.yarn-bow__edge')) / 1000, art = bowArt(root.clientWidth, 'yarn-bow__canvas');
        root.classList.add('is-yarn');
        yarn.put(root, art.canvas, -ROOM, -ROOM);
        if (!first || still.matches) {
            art.paint(TIED);
            return;
        }
        var begun = null;
        window.requestAnimationFrame(function frame(now) {
            begun = begun === null ? now : begun;
            var time = Math.min(TIED, (now - begun) / 1000 + passed);
            art.paint(time);
            if (time < TIED && art.canvas.isConnected) {
                window.requestAnimationFrame(frame);
            }
        });
    }

    // ---- Ücretsiz kargo çubuğu: örülen kısım kumaş, kalanı yumağa giden ip; sınır geçilince ucu fiyonkla bağlanır.
    // Uzama hareketi site.js'te (genişlik); kumaş o genişlikle birlikte açılır.
    function bar(root) {
        var d = density(), holder = root.querySelector('.knit-bar__wool'), track = holder.parentNode;
        var done = Boolean(root.querySelector('.knit-bar__bow')), wool = yarn.wool(done ? yarn.SAGE : yarn.ROSE);
        var width = root.clientWidth, now = Number(root.getAttribute('data-knit-bar')), moving = holder.getAnimations ? holder.getAnimations()[0] : null;
        root.classList.add('is-yarn');

        function knit(percent) {
            var old = holder.querySelector('canvas'), wide = track.clientWidth * percent / 100, long = 12.6;
            if (old) {
                old.remove();
            }
            if (wide < long) {
                return;
            }
            var count = Math.max(2, Math.round((wide - long) / 7.2) + 1);
            yarn.put(holder, yarn.fabric(wool, { count: count, pitch: (wide - long) / (count - 1), wales: 2, wale: 8, long: long, thick: 1.5, room: 6, index: 0, joined: false, scale: d.scale, detail: d.detail, name: 'knit-bar__fabric' }), -6, -6);
        }

        // Tutar azaldıysa örgü eski boyundan sökülür; bitince ucu düzgün hâliyle yeniden çizilir.
        var before = Number(root.getAttribute('data-knit-from')) || 0;
        if (moving && moving.playState !== 'finished' && before > now) {
            knit(before);
            moving.finished.then(function () { knit(now); }, function () { knit(now); });
        } else {
            knit(now);
        }

        if (done) {
            var small = bowArt(50, 'knit-bar__knot');
            small.paint(TIED);
            yarn.put(root, small.canvas, width - 44 - ROOM, -4 - ROOM);
            return;
        }
        var radius = 11.5, ball = yarn.ball(wool, radius, d.detail);
        root.insertBefore(yarn.thread(wool, {
            from: 0, to: width - radius, height: 24, thick: 1.3, scale: d.scale, detail: d.detail, name: 'knit-bar__thread',
            level: function (x) { return 12.5 + Math.sin(x / 15) * 0.9 + Math.sin(x / 37 + 1) * 1.3 + yarn.smooth((x - width + 46) / 30) * 4; }
        }), track);
        yarn.put(root, yarn.ground(radius, d.scale, 'knit-bar__shade'), width - radius * 2.3, 18);
        ball.className = 'knit-bar__yarn';
        ball.style.width = ball.style.height = radius * 2 + 8 + 'px';
        yarn.put(root, ball, width - radius * 2 - 4, -3.5);
    }

    // ---- Boş sepet: yumak soldan yuvarlanıp durur, arkasında ip bırakır. Yumak döner, üstündeki ışık yerinde kalır.
    function roll(root, first) {
        var d = density(), wool = yarn.wool(yarn.ROSE), radius = 30, size = radius * 2 + 8, middle = root.clientWidth / 2;
        var passed = played(root.querySelector('.yarn-roll__ball'));
        root.classList.add('is-yarn');
        root.classList.toggle('is-settled', !first);

        function level(x) {
            var calm = 1 - yarn.smooth((x - middle + 50) / 40); // yumağa yaklaşırken yere yatar
            return 64.5 - (1.6 + Math.sin(x / 13) * 1.7 + Math.sin(x / 29 + 2) * 1.9) * calm;
        }
        var rope = yarn.thread(wool, { from: 0, to: middle - 2, level: level, height: 72, thick: 1.8, drop: 0.75, scale: d.scale, detail: d.detail, name: 'yarn-roll__rope' });
        var g = rope.getContext('2d'); // ipin başı: düz kesik yerine açılmış uç
        g.clearRect(0, 0, 10, 72);
        fray(g, wool, { at: function (t) { return { x: 10 + t * 60, y: level(10 + t * 60) }; } }, 0, 1.8);
        yarn.put(root, rope, 0, 0);

        var body = document.createElement('span');
        body.className = 'yarn-roll__body';
        yarn.put(body, yarn.ground(radius, d.scale, 'yarn-roll__shade'), size / 2 - radius * 1.3, 60);
        [[yarn.ball(wool, radius, d.detail, true), 'yarn-roll__spin'], [yarn.sphere(radius, d.detail), 'yarn-roll__light']].forEach(function (layer) {
            layer[0].className = layer[1];
            layer[0].style.width = layer[0].style.height = size + 'px';
            yarn.put(body, layer[0], 0, 2);
        });
        yarn.put(root, body, middle - size / 2, 0);
        if (first && passed && root.getAnimations) {
            root.getAnimations({ subtree: true }).forEach(function (move) { move.currentTime = passed; });
        }
    }

    // ---- Görünür olunca çizilir (kapalı yan panelde genişlik 0'dır), genişliği değişince yenilenir.
    var widths = new WeakMap();
    var watcher = new ResizeObserver(function (entries) {
        entries.forEach(function (entry) {
            var root = entry.target, width = root.clientWidth, last = widths.get(root);
            if (!width || width === last) {
                return;
            }
            widths.set(root, width);
            Array.prototype.forEach.call(root.querySelectorAll('canvas, .yarn-roll__body'), function (old) { old.remove(); });
            Object.keys(KINDS).forEach(function (kind) {
                if (root.classList.contains(kind)) {
                    KINDS[kind](root, last === undefined);
                }
            });
        });
    });

    function find() {
        Array.prototype.forEach.call(document.querySelectorAll('.yarn-bow, .knit-bar, .yarn-roll'), function (root) {
            if (!widths.has(root)) {
                watcher.observe(root);
            }
        });
    }

    find();
    document.addEventListener('htmx:afterSettle', find);
}());
