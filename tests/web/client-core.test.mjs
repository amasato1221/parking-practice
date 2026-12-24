import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
  chooseSecret, describeState, hasOrientation, retryDelay, uiRotation,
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

test('状態の表示', () => {
  const view = (state, reliable, canResume) => describeState({ state, reliable, canResume });
  assert.equal(view('paused', true, true).resume, true);
  assert.equal(view('paused', true, false).resume, false);
  assert.match(view('active', false, false).text, /立てて/);
  assert.equal(view('active', true, false).text, '操作できます');
  assert.equal(view('waiting', false, false).text, '準備しています');
  assert.equal(view('waiting', true, false).text, '準備しています');
});
