import {
  chooseSecret, describeState, hasOrientation, pedalDepth, retryDelay, turnWheel, uiRotation,
} from './client-core.js';

const $ = (id) => document.getElementById(id);
const store = 'parking-practice';
const urlToken = new URLSearchParams(location.search).get('t');
let socket = null;
let failures = 0;
let latest = null;
let started = false;
let wheel = 0; // 指で回したハンドルの角度
const held = { throttle: 0, brake: 0, view: 'Front' };

function show(text) {
  $('status').textContent = text;
}

function send(message) {
  // 送り切れずに溜まっているときは、古い操作を後から届けないよう捨てる。
  if (socket?.readyState === WebSocket.OPEN && socket.bufferedAmount === 0) {
    socket.send(JSON.stringify(message));
  }
}

let rotation = 90;

function rotateScreen() {
  if (latest) {
    rotation = uiRotation(latest.beta, latest.gamma);
    document.documentElement.style.setProperty('--rotation', `${rotation}deg`);
  }
}

/** 画面が縦向きのときだけ、CSSで操作画面を回している。 */
function shownRotation() {
  return matchMedia('(orientation: portrait)').matches ? rotation : 0;
}

function setPedal(name, depth) {
  held[name] = depth;
  $(name).style.setProperty('--depth', depth);
}

function setUpPedal(name) {
  const pedal = $(name);
  let start = null;
  pedal.addEventListener('pointerdown', (event) => {
    // 片方のペダルに2本目の指が触れても、最初の指だけを追う。
    if (start === null) {
      start = { id: event.pointerId, x: event.clientX, y: event.clientY };
      pedal.setPointerCapture(event.pointerId);
      setPedal(name, pedalDepth(start, start, 0));
    }
  });
  pedal.addEventListener('pointermove', (event) => {
    if (start?.id === event.pointerId) {
      setPedal(name, pedalDepth(start, { x: event.clientX, y: event.clientY }, shownRotation()));
    }
  });
  // 指を離したときも、通知などで操作が打ち切られたときも、必ず0に戻す。
  pedal.addEventListener('lostpointercapture', () => {
    start = null;
    setPedal(name, 0);
  });
}

function setWheel(degrees) {
  wheel = degrees;
  $('wheel').style.setProperty('--turn', `${degrees}deg`);
}

function setUpWheel() {
  const element = $('wheel');
  let last = null;
  element.addEventListener('pointerdown', (event) => {
    if (last === null) {
      last = { id: event.pointerId, x: event.clientX, y: event.clientY };
      element.setPointerCapture(event.pointerId);
    }
  });
  element.addEventListener('pointermove', (event) => {
    if (last?.id === event.pointerId) {
      const box = element.getBoundingClientRect();
      const center = { x: box.x + box.width / 2, y: box.y + box.height / 2 };
      const point = { id: event.pointerId, x: event.clientX, y: event.clientY };
      setWheel(turnWheel(wheel, center, last, point));
      last = point;
    }
  });
  // 指を離しても、実車で手を止めたときと同じように、角度を保つ。
  element.addEventListener('lostpointercapture', () => {
    last = null;
  });
}

function setView(view) {
  held.view = view;
  for (const button of document.querySelectorAll('[data-view]')) {
    button.setAttribute('aria-pressed', button.dataset.view === view);
  }
}

function onOrientation(event) {
  if (!hasOrientation(event)) {
    return;
  }
  const first = latest === null;
  latest = { beta: event.beta, gamma: event.gamma };
  if (first) {
    rotateScreen();
  }
  send({ type: 'input', time: event.timeStamp, beta: event.beta, gamma: event.gamma, ...held });
}

function connect() {
  const saved = JSON.parse(sessionStorage.getItem(store) ?? 'null');
  const secret = chooseSecret(urlToken, saved) ?? '';
  socket = new WebSocket(`wss://${location.host}/ws?t=${encodeURIComponent(secret)}`);
  socket.onmessage = (event) => {
    const message = JSON.parse(event.data);
    if (message.type === 'welcome') {
      failures = 0;
      sessionStorage.setItem(store, JSON.stringify({ token: urlToken, key: message.key }));
    } else if (message.type === 'ping') {
      send({ type: 'pong', id: message.id, time: performance.now() });
    } else {
      const view = describeState(message);
      show(view.text);
      $('resume').hidden = !view.resume;
      $('control').classList.toggle('alert', view.alert);
      $('speed').textContent = message.speed;
      for (const button of document.querySelectorAll('[data-gear]')) {
        button.setAttribute('aria-pressed', button.dataset.gear === message.gear);
      }
    }
  };
  socket.onclose = (event) => {
    $('resume').hidden = true;
    $('control').classList.remove('alert');
    setView('Front'); // PC側も、つなぎ直すと前に戻す
    if (event.code === 1008) {
      show('このQRコードは使えません。PCで新しいQRコードを表示して読み取ってください');
      return;
    }
    show('PCにつなぎ直しています');
    setTimeout(connect, retryDelay(failures++));
  };
}

async function keepScreenOn() {
  try {
    await navigator.wakeLock?.request('screen');
  } catch {
    // 省電力モードなどで断られても、操作はできるので続ける。
  }
}

/** 傾きで操作を始める。 */
async function start() {
  if (started) {
    return;
  }
  if (typeof DeviceOrientationEvent === 'undefined') {
    show(`${window.isSecureContext ? 'この端末では' : '暗号化通信ではないため、'}傾きを使えません。「指で回して操作する」を押してください`);
    return;
  }
  // iPhoneでは、ボタンを押した直後にだけ許可を求められる。
  if (typeof DeviceOrientationEvent.requestPermission === 'function') {
    const permission = await DeviceOrientationEvent.requestPermission().catch(() => 'denied');
    if (permission !== 'granted') {
      show('傾きの利用が許可されていません。「指で回して操作する」を押すか、Safariを完全に終了してから開き直してください');
      return;
    }
  }
  window.addEventListener('deviceorientation', onOrientation);
  setTimeout(() => {
    if (latest === null) {
      show('傾きの値が届きません。この端末では使えない可能性があります');
    }
  }, 2000);
  await open();
}

/** 傾きを使わず、画面のハンドルを指で回して操作を始める。 */
async function startTouch() {
  if (started) {
    return;
  }
  $('wheel').hidden = false;
  $('control').classList.add('touch');
  // 指が止まっている間も、つながっていることをPCに伝え続ける。
  setInterval(() => send({ type: 'wheel', time: performance.now(), degrees: wheel, ...held }), 1000 / 60);
  await open();
}

/** 操作画面に切り替えて、PCにつなぐ。 */
async function open() {
  started = true;
  $('start').hidden = true;
  $('control').hidden = false;
  show('');
  await keepScreenOn();
  connect();
}

$('start-button').addEventListener('click', start);
$('start-touch').addEventListener('click', startTouch);

/** 別の指がペダルを押している間も反応するボタンにする。iPhoneでは、その間 click が届かない。 */
function onPress(button, action) {
  button.addEventListener('pointerdown', action);
}

onPress($('center'), () => {
  rotateScreen();
  setWheel(0);
  send({ type: 'center' });
});
onPress($('resume'), () => send({ type: 'resume' }));
onPress($('restart'), () => send({ type: 'restart' }));
for (const button of document.querySelectorAll('[data-gear]')) {
  onPress(button, () => send({ type: 'shift', gear: button.dataset.gear }));
}
for (const button of document.querySelectorAll('[data-view]')) {
  onPress(button, () => setView(button.dataset.view));
}
setUpPedal('throttle');
setUpPedal('brake');
setUpWheel();
document.addEventListener('visibilitychange', () => {
  // 画面を離れると点灯の維持が解除されるため、戻ったときに頼み直す。
  if (started && document.visibilityState === 'visible') {
    keepScreenOn();
  }
});
