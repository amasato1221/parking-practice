import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
  chooseSecret, describeState, hasOrientation, pedalDepth, retryDelay, turnWheel, uiRotation,
} from '../../src/ParkingPractice.Connection/wwwroot/client-core.js';

test('姿勢の値がそろっているかの全4通り', () => {
  assert.equal(hasOrientation({ beta: 1, gamma: 2 }), true);
  assert.equal(hasOrientation({ beta: 1, gamma: null }), false);
  assert.equal(hasOrientation({ beta: null, gamma: 2 }), false);
  assert.equal(hasOrientation({ beta: null, gamma: null }), false);
});

test('横に持つ向きに合わせて画面を回す', () => {
  assert.equal(uiRotation(0, -80), 90);
  assert.equal(uiRotation(0, 80), -90);
});

test('つなぎ直しの間隔は徐々に延び、4秒で止まる', () => {
  assert.deepEqual([0, 1, 4, 10].map(retryDelay), [250, 500, 4000, 4000]);
});

test('合言葉の選び方', () => {
  const saved = { token: 'a', key: 'k' };
  assert.equal(chooseSecret('a', saved), 'k'); // 同じQRコードの画面を開き直した
  assert.equal(chooseSecret('b', saved), 'b'); // 新しいQRコードを読んだ
  assert.equal(chooseSecret(null, saved), 'k'); // 合言葉なしで開いた
  assert.equal(chooseSecret('a', null), 'a'); // 初めて
  assert.equal(chooseSecret(null, null), null);
});

test('指を滑らせた量でペダルの深さが変わる', () => {
  const start = { x: 100, y: 100 };
  const depth = (x, y, rotation) => Math.round(pedalDepth(start, { x, y }, rotation) * 1000) / 1000;
  assert.equal(depth(100, 100, 90), 0.2); // 置いただけ
  // 画面を回す向きごとに、操作画面での「上」が変わる。
  assert.equal(depth(155, 100, 90), 0.6);
  assert.equal(depth(45, 100, -90), 0.6);
  assert.equal(depth(100, 45, 0), 0.6);
  assert.equal(depth(100, 200, 90), 0.2); // 横への動きは無視する
  assert.equal(depth(500, 100, 90), 1); // 上限と下限
  assert.equal(depth(0, 100, 90), 0);
});

test('指でハンドルを回す', () => {
  const center = { x: 100, y: 100 };
  const turn = (degrees, from, to) =>
    Math.round(turnWheel(degrees, center, { x: from[0], y: from[1] }, { x: to[0], y: to[1] }) * 1000) / 1000;
  assert.equal(turn(0, [100, 0], [200, 100]), 90); // 上から右へ回すと、右に切れる
  assert.equal(turn(10, [100, 0], [0, 100]), -80);
  assert.equal(turn(170, [0, 110], [0, 90]), 181.421); // 真左をまたいでも飛ばない
  assert.equal(turn(500, [100, 0], [200, 100]), 540); // 上限と下限
  assert.equal(turn(-500, [100, 0], [0, 100]), -540);
  assert.equal(turn(30, [110, 100], [200, 100]), 30); // 中心の近くは無視する
  assert.equal(turn(30, [200, 100], [100, 110]), 30);
});

test('状態の表示', () => {
  const view = (state, reliable, canResume, notice = 'None') =>
    describeState({ state, reliable, canResume, notice });
  assert.equal(view('paused', true, true).resume, true);
  assert.equal(view('paused', true, false).resume, false);
  assert.equal(view('paused', true, false, 'Contact').alert, false);
  assert.match(view('active', false, false).text, /立てて/);
  assert.equal(view('active', true, false).text, '');
  assert.equal(view('waiting', false, false).text, '準備しています');
  assert.equal(view('waiting', true, false).text, '準備しています');
});

test('運転中の知らせ', () => {
  const view = (notice) => describeState({ state: 'active', reliable: true, canResume: false, notice, score: 85 });
  assert.match(view('Contact').text, /当たりました/);
  assert.equal(view('Contact').alert, true);
  assert.match(view('BrakeToShift').text, /ブレーキ/);
  assert.equal(view('BrakeToShift').alert, false);
  assert.match(view('OutsideSlot').text, /収まっていません/);
  assert.match(view('WrongDirection').text, /逆/);
  assert.match(view('Completed').text, /駐車できました。85点/);
});
