// 画面に依存しない判断をまとめた部品。単体テストの対象にする。

/** 端末の姿勢の値がそろっているか。センサーのない機器では null が届く。 */
export function hasOrientation(event) {
  return Number.isFinite(event.beta) && Number.isFinite(event.gamma);
}

/**
 * 横に持ったとき操作画面が正しい向きに見えるよう、画面を回す角度を返す。
 * 端末の右の縁が上なら90度、左の縁が上なら-90度。
 */
export function uiRotation(beta, gamma) {
  const rad = Math.PI / 180;
  const x = -Math.cos(beta * rad) * Math.sin(gamma * rad);
  return x >= 0 ? 90 : -90;
}

/** 次につなぐまでの待ち時間。続けて失敗するほど長くする。 */
export function retryDelay(failures) {
  return Math.min(250 * 2 ** failures, 4000);
}

/** 接続に使う合言葉を選ぶ。新しいQRコードを読んだときは古い鍵を使わない。 */
export function chooseSecret(urlToken, saved) {
  if (saved && (!urlToken || saved.token === urlToken)) {
    return saved.key;
  }
  return urlToken;
}

/** 指を置いた直後のペダルの深さ。 */
const TOUCH_DEPTH = 0.2;

/** いっぱいまで踏み込むのに必要な、指を滑らせる長さ(画面の点)。 */
const FULL_TRAVEL = 110;

/**
 * 指を滑らせた量から、ペダルの深さ(0〜1)を求める。
 * 画面を回して表示しているため、操作画面での「上」へ動いた量に直してから計算する。
 */
export function pedalDepth(start, point, rotation) {
  const rad = (rotation * Math.PI) / 180;
  const up = (point.x - start.x) * Math.sin(rad) - (point.y - start.y) * Math.cos(rad);
  const depth = TOUCH_DEPTH + (up / FULL_TRAVEL) * (1 - TOUCH_DEPTH);
  return Math.min(Math.max(depth, 0), 1);
}

/** ハンドルをいっぱいまで切ったときの角度。 */
const MAX_WHEEL = 540;

/** ハンドルの中心のすぐ近くでは、指のわずかな動きで大きく回るため無視する(画面の点)。 */
const HUB_RADIUS = 20;

/**
 * 指でハンドルを回した後の角度(右が正)を求める。
 * 中心から見た指の向きの変化だけを使うため、操作画面を回して表示していても変わらない。
 */
export function turnWheel(degrees, center, from, to) {
  const a = { x: from.x - center.x, y: from.y - center.y };
  const b = { x: to.x - center.x, y: to.y - center.y };
  if (Math.min(Math.hypot(a.x, a.y), Math.hypot(b.x, b.y)) < HUB_RADIUS) {
    return degrees;
  }
  const turned = Math.atan2(a.x * b.y - a.y * b.x, a.x * b.x + a.y * b.y) * (180 / Math.PI);
  return Math.min(Math.max(degrees + turned, -MAX_WHEEL), MAX_WHEEL);
}

const notices = {
  Contact: '当たりました。反対の方向へ動かしてください',
  BrakeToShift: '止まってブレーキを踏みながら切り替えてください',
  OutsideSlot: '枠に収まっていません。ブレーキを踏んで切り替え、動かし直してください',
  WrongDirection: '前後の向きが逆です。入れ直してください',
};

/** PCから届いた状態を、画面に出す文とボタンに変える。 */
export function describeState(message) {
  if (message.state === 'paused') {
    return message.canResume
      ? { text: '一時停止中です。「再開」を押してください', resume: true, alert: false }
      : { text: '操作が途切れたため停止しました', resume: false, alert: false };
  }
  if (message.state !== 'active') {
    return { text: '準備しています', resume: false, alert: false };
  }
  if (message.notice === 'Completed') {
    return { text: `駐車できました。${message.score}点です。「やり直す」でもう一度練習できます`, resume: false, alert: false };
  }
  const text = notices[message.notice];
  if (text) {
    return { text, resume: false, alert: message.notice === 'Contact' };
  }
  return { text: message.reliable ? '' : '端末を立てて持ってください', resume: false, alert: false };
}
