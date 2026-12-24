// 操作画面を実際のブラウザで動かすテスト。PC側の通信は模擬する。
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { after, before, test } from 'node:test';
import { chromium } from 'playwright';

const root = new URL('../../src/ParkingPractice.Connection/wwwroot/', import.meta.url);
const types = { html: 'text/html', js: 'text/javascript', css: 'text/css' };
const executed = []; // 実行された範囲。すべてのテストの結果を合わせて網羅を確かめる。
let browser;
let source;

before(async () => {
  browser = await chromium.launch();
  source = await readFile(new URL('app.js', root), 'utf8');
});

after(async () => {
  await browser.close();
});

/** 操作画面を開く。setup はページの読み込み前にブラウザ内で実行する。 */
async function open(t, { origin = 'https://phone.test', query = '?t=token', setup = () => {}, onSocket } = {}) {
  const context = await browser.newContext({ viewport: { width: 390, height: 844 } });
  const page = await context.newPage();
  page.setDefaultTimeout(5000);
  const sockets = [];
  await page.routeWebSocket('**/ws*', (ws) => {
    const socket = { ws, url: ws.url(), messages: [] };
    sockets.push(socket);
    ws.onMessage((text) => socket.messages.push(JSON.parse(text)));
    onSocket?.(ws, sockets.length);
  });
  await page.route('**/*', async (route) => {
    const name = new URL(route.request().url()).pathname.slice(1) || 'index.html';
    const body = await readFile(new URL(name, root)).catch(() => null);
    await route.fulfill(body
      ? { body, contentType: `${types[name.split('.').pop()]}; charset=utf-8` }
      : { status: 404 });
  });
  await page.addInitScript(() => {
    DeviceOrientationEvent.requestPermission = async () => 'granted';
    window.tilt = (beta, gamma) =>
      window.dispatchEvent(new DeviceOrientationEvent('deviceorientation', { beta, gamma }));
  });
  await page.addInitScript(setup);
  await page.coverage.startJSCoverage({ resetOnNavigation: false });
  await page.goto(`${origin}/${query}`);
  t.after(async () => {
    const coverage = await page.coverage.stopJSCoverage();
    for (const script of coverage.filter((s) => s.url.endsWith('/app.js'))) {
      const covered = new Uint8Array(source.length);
      // 外側の範囲から順に並ぶため、内側の範囲で上書きすると最終的な実行回数になる。
      for (const range of script.functions.flatMap((f) => f.ranges)) {
        covered.fill(range.count > 0 ? 1 : 0, range.startOffset, range.endOffset);
      }
      executed.push(covered);
    }
    await context.close();
  });
  return {
    page,
    sockets,
    start: () => page.click('#start-button'),
    status: (text) => page.waitForFunction(
      (expected) => document.getElementById('status').textContent.includes(expected), text),
  };
}

async function until(condition) {
  for (let i = 0; i < 300; i++) {
    if (condition()) {
      return;
    }
    await new Promise((resolve) => setTimeout(resolve, 10));
  }
  assert.fail('時間内に条件を満たしませんでした');
}

test('傾きを送り、PCの状態を表示する', async (t) => {
  const { page, sockets, start, status } = await open(t);
  await start();
  await until(() => sockets.length === 1);
  assert.match(sockets[0].url, /\/ws\?t=token$/);
  const { ws, messages } = sockets[0];
  ws.send(JSON.stringify({ type: 'welcome', key: 'k' }));
  ws.send(JSON.stringify({ type: 'ping', id: 7 }));
  await until(() => messages.some((m) => m.type === 'pong' && m.id === 7 && m.time > 0));
  await page.evaluate(() => window.tilt(10, 80));
  await until(() => messages.some((m) => m.type === 'input' && m.beta === 10 && m.gamma === 80 && m.time > 0));
  const rotation = () => page.evaluate(() => document.documentElement.style.getPropertyValue('--rotation'));
  assert.equal(await rotation(), '-90deg');
  await page.evaluate(() => window.tilt(10, -80)); // 2回目以降は、勝手に画面を回さない
  assert.equal(await rotation(), '-90deg');
  await page.click('#center');
  assert.equal(await rotation(), '90deg');
  await until(() => messages.some((m) => m.type === 'center'));

  ws.send(JSON.stringify({ type: 'state', state: 'active', wheel: 45, reliable: true, canResume: false }));
  await status('操作できます');
  assert.equal(await page.evaluate(() => document.getElementById('wheel').style.transform), 'rotate(45deg)');
  assert.equal(await page.isVisible('#resume'), false);
  ws.send(JSON.stringify({ type: 'state', state: 'paused', wheel: 45, reliable: true, canResume: true }));
  await status('「再開」');
  await page.click('#resume');
  await until(() => messages.some((m) => m.type === 'resume'));
});

test('切れたら、受け取った鍵で自動的につなぎ直す', async (t) => {
  const { page, sockets, start, status } = await open(t, {
    onSocket: (ws, count) => {
      if (count === 1) {
        ws.send(JSON.stringify({ type: 'welcome', key: 'secret-key' }));
        setTimeout(() => ws.close({ code: 1001 }), 100);
      }
    },
  });
  await start();
  await status('つなぎ直しています');
  await page.click('#center'); // 切断中の操作は送らずに捨てる
  await until(() => sockets.length === 2);
  assert.match(sockets[1].url, /t=secret-key$/);
  assert.deepEqual(sockets[1].messages.filter((m) => m.type === 'center'), []);
});

test('使えないQRコードならつなぎ直さない', async (t) => {
  const { sockets, start, status } = await open(t, {
    query: '', onSocket: (ws) => ws.close({ code: 1008, reason: 'pairing' }),
  });
  await start();
  await status('このQRコードは使えません');
  await new Promise((resolve) => setTimeout(resolve, 600));
  assert.equal(sockets.length, 1);
  assert.match(sockets[0].url, /t=$/);
});

test('通信が詰まっている間の操作は捨てる', async (t) => {
  const { page, sockets, start } = await open(t);
  await page.evaluate(() => {
    window.WebSocket = class extends WebSocket {
      constructor(url) {
        super(url);
        Object.defineProperty(this, 'bufferedAmount', { get: () => window.backlog });
      }
    };
  });
  await start();
  await until(() => sockets.length === 1);
  await page.waitForTimeout(100);
  await page.evaluate(() => { window.backlog = 1; window.tilt(1, -80); window.backlog = 0; window.tilt(2, -80); });
  await until(() => sockets[0].messages.length > 0);
  assert.deepEqual(sockets[0].messages.map((m) => m.beta), [2]);
});

for (const [name, setup] of [
  ['断られた', () => { DeviceOrientationEvent.requestPermission = async () => 'denied'; }],
  ['求められなかった', () => { DeviceOrientationEvent.requestPermission = async () => { throw new Error(); }; }],
]) {
  test(`傾きの許可を${name}とき`, async (t) => {
    const { page, sockets, start, status } = await open(t, { setup });
    await start();
    await status('許可されていません');
    assert.equal(sockets.length, 0);
    assert.equal(await page.isVisible('#start-button'), true);
  });
}

test('許可の要らない端末では、そのまま始める', async (t) => {
  const { sockets, start } = await open(t, { setup: () => { delete DeviceOrientationEvent.requestPermission; } });
  await start();
  await until(() => sockets.length === 1);
});

for (const [origin, text] of [
  ['https://phone.test', 'この端末では傾きを使えません'],
  ['http://phone.test', '暗号化通信ではない'],
]) {
  test(`傾きの機能がないとき: ${origin}`, async (t) => {
    const { start, status } = await open(t, { origin, setup: () => { delete window.DeviceOrientationEvent; } });
    await start();
    await status(text);
  });
}

test('傾きの値が空なら知らせる', async (t) => {
  const { page, sockets, start, status } = await open(t);
  await start();
  await until(() => sockets.length === 1);
  await page.evaluate(() => window.tilt(null, null));
  await page.click('#center'); // 値がなくても失敗しない
  await status('傾きの値が届きません');
  assert.equal(sockets[0].messages.some((m) => m.type === 'input'), false);
});

test('画面の点灯を保ち、二重には始めない', async (t) => {
  const { page, sockets } = await open(t, {
    setup: () => {
      window.locks = 0;
      Object.defineProperty(navigator, 'wakeLock', {
        value: { request: async () => { window.locks++; throw new Error('省電力モード'); } },
      });
      Object.defineProperty(document, 'visibilityState', { get: () => window.visibility ?? 'visible' });
    },
  });
  const change = (value) => page.evaluate((v) => {
    window.visibility = v;
    document.dispatchEvent(new Event('visibilitychange'));
    return window.locks;
  }, value);
  // (開始済みか, 表示中か) の全4通り。
  assert.equal(await change('visible'), 0);
  assert.equal(await change('hidden'), 0);
  await page.evaluate(() => {
    const button = document.getElementById('start-button');
    button.click();
    setTimeout(() => button.click(), 50);
  });
  await until(() => sockets.length === 1);
  await page.waitForTimeout(200);
  assert.equal(sockets.length, 1);
  assert.equal(await change('hidden'), 1);
  assert.equal(await change('visible'), 2);
});

test('点灯の維持に対応しない端末でも始められる', async (t) => {
  const { sockets, start } = await open(t, {
    setup: () => { Object.defineProperty(navigator, 'wakeLock', { value: undefined }); },
  });
  await start();
  await until(() => sockets.length === 1);
});

test('app.js のすべての命令と分岐を実行した', () => {
  const missed = [...source].map((c, i) => (executed.some((e) => e[i]) ? ' ' : c)).join('').trim();
  assert.equal(missed.replaceAll(/\s+/g, ' '), '');
});
