import { chooseSecret, describeState, hasOrientation, retryDelay, uiRotation } from './client-core.js';

const $ = (id) => document.getElementById(id);
const store = 'parking-practice';
const urlToken = new URLSearchParams(location.search).get('t');
let socket = null;
let failures = 0;
let latest = null;
let started = false;

function show(text) {
  $('status').textContent = text;
}

function send(message) {
  // 送り切れずに溜まっているときは、古い操作を後から届けないよう捨てる。
  if (socket?.readyState === WebSocket.OPEN && socket.bufferedAmount === 0) {
    socket.send(JSON.stringify(message));
  }
}

function rotateScreen() {
  if (latest) {
    document.documentElement.style.setProperty('--rotation', `${uiRotation(latest.beta, latest.gamma)}deg`);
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
  send({ type: 'input', time: event.timeStamp, beta: event.beta, gamma: event.gamma });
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
      $('wheel').style.transform = `rotate(${message.wheel}deg)`;
    }
  };
  socket.onclose = (event) => {
    $('resume').hidden = true;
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

async function start() {
  if (started) {
    return;
  }
  if (typeof DeviceOrientationEvent === 'undefined') {
    show(window.isSecureContext ? 'この端末では傾きを使えません' : '暗号化通信ではないため、傾きを使えません');
    return;
  }
  // iPhoneでは、ボタンを押した直後にだけ許可を求められる。
  if (typeof DeviceOrientationEvent.requestPermission === 'function') {
    const permission = await DeviceOrientationEvent.requestPermission().catch(() => 'denied');
    if (permission !== 'granted') {
      show('傾きの利用が許可されていません。Safariを完全に終了してから開き直してください');
      return;
    }
  }
  started = true;
  $('start').hidden = true;
  $('control').hidden = false;
  window.addEventListener('deviceorientation', onOrientation);
  setTimeout(() => {
    if (latest === null) {
      show('傾きの値が届きません。この端末では使えない可能性があります');
    }
  }, 2000);
  await keepScreenOn();
  connect();
}

$('start-button').addEventListener('click', start);
$('center').addEventListener('click', () => {
  rotateScreen();
  send({ type: 'center' });
});
$('resume').addEventListener('click', () => send({ type: 'resume' }));
document.addEventListener('visibilitychange', () => {
  // 画面を離れると点灯の維持が解除されるため、戻ったときに頼み直す。
  if (started && document.visibilityState === 'visible') {
    keepScreenOn();
  }
});
