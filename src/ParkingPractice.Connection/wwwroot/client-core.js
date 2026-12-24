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

/** PCから届いた状態を、画面に出す文とボタンに変える。 */
export function describeState(message) {
  if (message.state === 'paused') {
    return message.canResume
      ? { text: '一時停止中です。「再開」を押してください', resume: true }
      : { text: '操作が途切れたため停止しました', resume: false };
  }
  if (message.state === 'active' && !message.reliable) {
    return { text: '端末を立てて持ってください', resume: false };
  }
  return { text: message.state === 'active' ? '操作できます' : '準備しています', resume: false };
}
