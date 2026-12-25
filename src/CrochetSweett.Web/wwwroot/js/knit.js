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
    var TONES = [yarn.ROSE, yarn.MUSTARD, yarn.SAGE, yarn.NAVY];
    var put = yarn.put;

    function fabric(step, index, wool, last, joined, scale, detail) {
        var patch = step.querySelector('.knit__patch'), holder = step.querySelector('.knit__wool');
        var width = patch.clientWidth, height = patch.clientHeight;
        var full = Math.max(4, Math.round(width / PITCH)), pitch = width / full;
        var count = step.classList.contains('is-part') ? Math.round(full * 0.62) : full;
        if (last && count === full) {
            pitch = (width - LOOP) / (full - 1); // atkının ucu sayfa kenarını aşmasın
        }
        var wales = Math.max(3, Math.round(height / WALE));
        step.style.setProperty('--knit-edge', count * pitch + 'px');
        var c = yarn.fabric(wool, { count: count, pitch: pitch, wales: wales, wale: height / wales, long: LOOP, thick: THICK, room: ROOM, index: index, joined: joined, scale: scale, detail: detail, name: 'knit__fabric' });
        put(holder, c, -ROOM, -ROOM);
        return { x: patch.offsetLeft + count * pitch, wool: wool };
    }

    // Tığdan yumağa giden gevşek ip. Kumaşın altında baştan beri uzanır: örülürken tığ ipin üstünde ilerler.
    function thread(root, wool, from, to, middle, low, scale, detail) {
        var width = to - from, before = from - 6;
        function level(x) {
            var t = Math.max(0, x / width), wave = Math.sin(Math.PI * Math.min(1, t * 1.6)) + Math.sin(Math.PI * t);
            return middle + (low - middle) * yarn.smooth(t * 1.5) + Math.sin(x / 17) * 1.1 * wave + Math.sin(x / 39 + 1) * 1.5 * wave;
        }
        var c = yarn.thread(wool, { from: -before, to: width, level: level, height: low + 22, thick: 1.75, scale: scale, detail: detail, name: 'knit__thread' });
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

        put(root, yarn.ground(radius, scale, 'knit__thread'), right - radius * 2.3, ballTop + radius * 2 - 6);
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
