(function () {
  "use strict";

  const DATA = window.AOQI_PAPERDOLL;
  const appMain = document.getElementById("appMain");
  if (!DATA) {
    appMain.innerHTML =
      '<div style="padding:30px;color:#f87171;">未能加载 ./data/paperdoll_index.js，请先运行 export_paperdoll_hub.py 或双击 refresh_hub.bat。</div>';
    return;
  }

  const CART_KEY = "aoqi_asset_hub_cart_v1";
  const POS_NAME_BY_ID = Object.fromEntries(DATA.posLegend || []);
  const POS_CN = {
    0: "封面", 1: "卡签", 2: "徽章", 3: "前景装饰", 4: "前景饰品", 5: "标签", 6: "特殊光效",
    7: "插画", 8: "法阵前", 9: "翅膀前", 10: "骑宠前", 11: "面部装饰", 12: "豪车前",
    13: "装饰前", 14: "背饰前", 15: "披风前", 16: "头饰前", 17: "帽子前", 18: "头发前",
    19: "配饰前", 20: "浮空饰前", 21: "上身饰前", 22: "溜溜宠", 23: "左手持前", 24: "左腕前",
    25: "袖子前", 26: "左手型", 27: "素体臂前", 28: "上衣", 29: "素体头部", 30: "面饰后",
    31: "套装", 32: "左腕后", 33: "左手持后", 34: "裙摆", 35: "靴子", 36: "服装躯干",
    37: "鞋子", 38: "袜子", 39: "素体躯干", 40: "素体下身", 41: "鞋子后", 42: "裙摆后",
    43: "右手持", 44: "袖子后", 45: "右手型", 46: "素体臂后", 47: "上身饰后", 48: "浮空饰后",
    49: "配饰后", 50: "头发后", 51: "帽子后", 52: "头饰后", 53: "披风后", 54: "背饰后",
    55: "装饰后", 56: "豪车后", 57: "翅膀后", 58: "骑宠后", 59: "背饰后后", 60: "法阵后",
    61: "脚底阴影", 62: "背景",
  };

  // Official SkinInfo row table (exact match to mmo.interfaces.avatar.SkinInfo)
  // [rowFront, rowBack, frameCount, fps]
  const ACTION_SPEC = {
    stand: { label: "站立", front: 0, back: 1, fps: 6 },
    walk:  { label: "行走", front: 2, back: 3, fps: 10 },
    sit:   { label: "施法", front: 4, back: 5, fps: 8 },
    ride:  { label: "骑乘", front: 6, back: 7, fps: 8 },
    fly:   { label: "飞行", front: 8, back: 9, fps: 8 },
  };

  const state = {
    subtab: "sandbox", // sandbox | panels | versions | inventory
    // Sandbox state
    presetId: "classic_space",
    modelType: 0,
    equipped: new Set([6, 7, 404, 405, 406, 407, 408]),
    wingId: "", // optional extra override wing/car
    mountMode: "none", // none | v1:<cid> | v2:<key>
    qiqiId: "30001", // "" or cid
    followPetId: "20496", // "" or cid
    action: "walk", // stand | walk | sit | ride | fly
    dir: "ld", // ld | rd | lu | ru
    playing: true,
    speed: 1.0,
    zoom: 1.8,
    bgMode: DATA.bgMaps && DATA.bgMaps.length ? DATA.bgMaps[0].id : "dark",
    clickWalk: true,
    showShadow: true,
    showCrosshair: false,
    showNameplate: true,
    hiddenPos: new Set(),
    // World simulation coords (in canvas pixel space)
    posX: 430,
    posY: 320,
    targetX: 430,
    targetY: 320,
    qiqiX: 355,
    qiqiY: 280,
    petX: 345,
    petY: 345,
    isMovingToClick: false,
    // Panels filter
    panelSec: "all",
    panelBg: "bg-dark-check",
    panelSearch: "",
    // Inventory filter
    invCat: "all",
    invSearch: "",
  };

  // Image cache
  const imgCache = new Map();
  function getImg(src) {
    if (!src) return null;
    if (!imgCache.has(src)) {
      const im = new Image();
      im.src = src;
      imgCache.set(src, im);
    }
    return imgCache.get(src);
  }

  // Cart integration (shared with index.html via localStorage)
  function loadCart() {
    try { return JSON.parse(localStorage.getItem(CART_KEY) || "[]"); }
    catch { return []; }
  }
  function saveCart(list) {
    try { localStorage.setItem(CART_KEY, JSON.stringify(list)); } catch {}
    const el = document.getElementById("cartCount");
    if (el) el.textContent = String(list.length);
  }
  function addToCart(item) {
    const cart = loadCart();
    const key = item.key || ("paperdoll:" + item.relPath);
    if (cart.some(c => c.key === key || c.relPath === item.relPath)) {
      toast("已在选品单中");
      return;
    }
    cart.push({
      key,
      title: item.title || item.name,
      relPath: item.relPath,
      layer: item.layer || "纸片人系统",
      dim: item.dim || "",
      thumb: item.thumb || "",
      tag: item.tag || "🎨 UI选型",
      note: item.note || "",
    });
    saveCart(cart);
    toast("已加入选品单：" + (item.title || item.name));
  }

  let toastTimer = null;
  function toast(msg) {
    const el = document.getElementById("toast");
    if (!el) return;
    el.textContent = msg;
    el.classList.add("show");
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.remove("show"), 1800);
  }
  function copyText(txt) {
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(txt).then(() => toast("已复制路径：" + txt)).catch(() => fallbackCopy(txt));
    } else {
      fallbackCopy(txt);
    }
  }
  function fallbackCopy(txt) {
    const ta = document.createElement("textarea");
    ta.value = txt;
    document.body.appendChild(ta);
    ta.select();
    try { document.execCommand("copy"); toast("已复制：" + txt); } catch {}
    ta.remove();
  }

  function esc(s) {
    return String(s == null ? "" : s)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
  }

  // Lightbox
  function openLightbox(title, src, swfRel, desc) {
    const modal = document.getElementById("lightboxModal");
    document.getElementById("lbTitle").textContent = title;
    const body = document.getElementById("lbBody");
    body.innerHTML =
      `<div class="lightbox-stage ${state.panelBg}"><img id="lbImg" src="${esc(src)}" alt="${esc(title)}" /></div>` +
      `<div style="display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap;">` +
      `<div><div style="font-size:13px;color:#dbe7ff;">${esc(desc || "")}</div><code class="path">${esc(swfRel || "")}</code></div>` +
      `<div style="display:flex;gap:8px;">` +
      `<button class="small" id="lbCopyBtn">复制 SWF 路径</button>` +
      `<button class="small primary" id="lbCartBtn">+ 加入选品单</button>` +
      `</div></div>`;
    document.getElementById("lbCopyBtn").onclick = () => copyText(swfRel);
    document.getElementById("lbCartBtn").onclick = () => addToCart({ name: title, relPath: swfRel, thumb: src, note: desc });
    modal.classList.add("open");
  }
  document.getElementById("lbCloseBtn").onclick = () => document.getElementById("lightboxModal").classList.remove("open");
  document.getElementById("lightboxModal").onclick = (e) => {
    if (e.target.id === "lightboxModal") e.target.classList.remove("open");
  };
  document.getElementById("lbZoomBtn").onclick = () => {
    const im = document.getElementById("lbImg");
    if (im) im.classList.toggle("zoom2");
  };

  // Preset application
  function applyPreset(presetId) {
    const pr = DATA.presets.find(p => p.id === presetId);
    if (!pr) return;
    state.presetId = pr.id;
    state.modelType = pr.model;
    state.equipped = new Set(pr.items);
    state.wingId = "";
    state.hiddenPos.clear();
    // Auto-switch to fly if preset has flying wing and currently flying, or keep current
    if (state.action === "fly" && !hasFlyingGear()) {
      state.action = "walk";
    }
  }

  function hasFlyingGear() {
    for (const cid of getActiveClothIds()) {
      const sk = DATA.skins[String(cid)];
      if (sk && sk.canFly) return true;
    }
    return false;
  }

  function getActiveClothIds() {
    const list = [];
    if (state.showShadow && DATA.skins["2"]) list.push(2);
    for (const cid of state.equipped) list.push(cid);
    if (state.wingId && DATA.skins[state.wingId]) {
      const wid = Number(state.wingId);
      if (!list.includes(wid)) list.push(wid);
    }
    if (state.mountMode.startsWith("v1:")) {
      const rid = Number(state.mountMode.slice(3));
      if (DATA.skins[String(rid)]) list.push(rid);
    }
    return list;
  }

  // Compute resolved active SkinPosInfo layer map (exact SceneAvatarProxy slot override order!)
  function resolveActiveLayers() {
    const byPos = new Map();
    const ids = getActiveClothIds();
    // Apply base items first, then outfit items, then explicit wing/car override, then V1 mount
    for (const cid of ids) {
      const sk = DATA.skins[String(cid)];
      if (!sk) continue;
      for (const part of sk.parts) {
        byPos.set(part.pos, { cid, skin: sk, part });
      }
    }
    // Draw order: SkinPosInfo.TOTAL-1 (62=back) down to 0 (front)
    return Array.from(byPos.entries())
      .sort((a, b) => b[0] - a[0])
      .map(([pos, entry]) => ({ pos, ...entry }));
  }

  // Draw a single skin part frame at current Canvas transform
  function drawSkinPart(ctx, skin, part, rowIdx, frameIdx, flipX) {
    if (!part.rows || !part.rows.length) return;
    const r = Math.min(rowIdx, part.rows.length - 1);
    const row = part.rows[r];
    if (!row || !row.length) return;
    const cell = row[frameIdx % row.length];
    if (!cell) return;
    const im = getImg(skin.sheet);
    if (!im || !im.complete || !im.naturalWidth) return;
    const [sx, sy, sw, sh, ox, oy] = cell;
    ctx.save();
    if (flipX) ctx.scale(-1, 1);
    ctx.drawImage(im, sx, sy, sw, sh, ox, oy, sw, sh);
    ctx.restore();
  }

  // Draw full composed player paperdoll (at origin 0,0)
  function drawPlayerPaperdoll(ctx, layers, actionKey, isBack, flipX, animSec) {
    const spec = ACTION_SPEC[actionKey] || ACTION_SPEC.stand;
    const rowIdx = isBack ? spec.back : spec.front;
    const frameIdx = Math.floor(animSec * spec.fps);
    for (const lay of layers) {
      if (state.hiddenPos.has(lay.pos)) continue;
      drawSkinPart(ctx, lay.skin, lay.part, rowIdx, frameIdx, flipX);
    }
  }

  // Draw Qiqi or Follow Pet (2 rows x 6 cols: Row 0 front, Row 1 back)
  // Official rules:
  //   Pets (2xxxx): stand = cols 4,5; walk = cols 0,1,2,3
  //   Qiqi (3xxxx): stand = cols 0,1,2,3; walk = cols 0,1,2,3
  function drawCompanionSkin(ctx, skin, isMoving, isBack, flipX, animSec) {
    if (!skin || !skin.parts || !skin.parts.length) return;
    const part = skin.parts[0];
    const rowIdx = isBack ? 1 : 0;
    const row = part.rows[Math.min(rowIdx, part.rows.length - 1)];
    if (!row || !row.length) return;
    let col;
    if (skin.cat === "follow_pet") {
      if (isMoving) {
        col = Math.floor(animSec * 8) % Math.min(4, row.length);
      } else {
        const standCols = row.length >= 6 ? [4, 5] : [0];
        col = standCols[Math.floor(animSec * 3.5) % standCols.length];
      }
    } else {
      // Qiqi: gentle bob + 0..3 cycle
      col = Math.floor(animSec * (isMoving ? 9 : 5)) % Math.min(4, row.length);
    }
    const cell = row[col % row.length];
    if (!cell) return;
    const im = getImg(skin.sheet);
    if (!im || !im.complete || !im.naturalWidth) return;
    const [sx, sy, sw, sh, ox, oy] = cell;
    ctx.save();
    if (flipX) ctx.scale(-1, 1);
    ctx.drawImage(im, sx, sy, sw, sh, ox, oy, sw, sh);
    ctx.restore();
  }

  // Draw RidePet V2 with exact movie + seat layers sandwiching the player!
  function drawRidePetV2(ctx, rp, layers, isMoving, isBack, flipX, animSec) {
    const want = (isBack ? "Action_lu" : "Action_ld") + (isMoving ? "wr" : "zr");
    const act = rp.actions[want] || rp.actions["Action_ldwr"] || rp.actions["Action_ldzr"] || Object.values(rp.actions)[0];
    if (!act) return;
    const curFrame = Math.floor(animSec * 15) % Math.max(1, act.totalFrames);

    function findKf(kfs) {
      for (const kf of kfs) {
        if (curFrame >= kf.i && curFrame < kf.i + kf.d) return kf;
      }
      return kfs[kfs.length - 1] || null;
    }

    ctx.save();
    if (flipX) ctx.scale(-1, 1);
    // Render layers in official Flash depth order: layerIndex 0 (back) -> seat -> layerIndex 2 (front)
    const sortedLayers = [...act.layers].sort((a, b) => a.index - b.index);
    for (const lay of sortedLayers) {
      const kf = findKf(lay.keyframes);
      if (!kf) continue;
      if (lay.type === "movie") {
        const sheetSrc = rp.sheets[String(kf.b)];
        const im = getImg(sheetSrc);
        if (im && im.complete && im.naturalWidth && kf.w > 0 && kf.h > 0) {
          ctx.drawImage(im, kf.x, kf.y, kf.w, kf.h, kf.ox, kf.oy, kf.w, kf.h);
        }
      } else if (lay.type === "seat" && kf.vis !== false) {
        const [a, b, c, d, tx, ty] = kf.m || [1, 0, 0, 1, 0, 0];
        ctx.save();
        ctx.transform(a, b, c, d, tx, ty);
        // Official ScenePlayer.avatarOffset = (0, -30)
        ctx.translate(0, -30);
        // Note: flipX is already applied at RidePet root, so draw player unflipped inside seat!
        drawPlayerPaperdoll(ctx, layers, "ride", isBack, false, animSec);
        ctx.restore();
      }
    }
    ctx.restore();
  }

  // Animation loop
  let animTime = 0;
  let lastTs = 0;
  let rafId = null;

  function tick(ts) {
    rafId = requestAnimationFrame(tick);
    if (!lastTs) lastTs = ts;
    const dt = Math.min(0.05, (ts - lastTs) / 1000);
    lastTs = ts;
    if (state.playing) animTime += dt * state.speed;

    if (state.subtab !== "sandbox") return;
    const canvas = document.getElementById("pdCanvas");
    if (!canvas) return;
    updateWorldSim(dt);
    renderSandbox(canvas);
  }

  function updateWorldSim(dt) {
    const moveSpd = state.action === "fly" ? 210 : state.mountMode !== "none" ? 225 : 155;
    const dx = state.targetX - state.posX;
    const dy = state.targetY - state.posY;
    const dist = Math.hypot(dx, dy);
    if (dist > 3) {
      state.isMovingToClick = true;
      const step = Math.min(dist, moveSpd * dt);
      state.posX += (dx / dist) * step;
      state.posY += (dy / dist) * step;
      state.dir = (dx >= 0 ? "r" : "l") + (dy >= 0 ? "d" : "u");
    } else {
      state.isMovingToClick = false;
    }

    // Smooth companion follow lag (official FollowSlowlyStrategy vibe!)
    const faceSign = state.dir.startsWith("r") ? -1 : 1;
    const qTargetX = state.posX + faceSign * 64 * (state.zoom / 1.8);
    const qTargetY = state.posY - 38 * (state.zoom / 1.8);
    state.qiqiX += (qTargetX - state.qiqiX) * Math.min(1, dt * 4.5);
    state.qiqiY += (qTargetY - state.qiqiY) * Math.min(1, dt * 4.5);

    const pTargetX = state.posX + faceSign * 82 * (state.zoom / 1.8);
    const pTargetY = state.posY + 18 * (state.zoom / 1.8);
    state.petX += (pTargetX - state.petX) * Math.min(1, dt * 3.4);
    state.petY += (pTargetY - state.petY) * Math.min(1, dt * 3.4);
  }

  function renderSandbox(canvas) {
    const rect = canvas.getBoundingClientRect();
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    const cw = Math.max(320, Math.round(rect.width));
    const ch = Math.max(320, Math.round(rect.height));
    if (canvas.width !== cw * dpr || canvas.height !== ch * dpr) {
      canvas.width = cw * dpr;
      canvas.height = ch * dpr;
    }
    const ctx = canvas.getContext("2d");
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    // 1. Background
    const bgMap = (DATA.bgMaps || []).find(m => m.id === state.bgMode);
    if (bgMap) {
      const im = getImg(bgMap.src);
      if (im && im.complete && im.naturalWidth) {
        const scale = Math.max(cw / im.naturalWidth, ch / im.naturalHeight);
        const dw = im.naturalWidth * scale;
        const dh = im.naturalHeight * scale;
        ctx.drawImage(im, (cw - dw) / 2, (ch - dh) / 2, dw, dh);
        ctx.fillStyle = "rgba(8,12,20,0.12)";
        ctx.fillRect(0, 0, cw, ch);
      } else {
        ctx.fillStyle = "#111927";
        ctx.fillRect(0, 0, cw, ch);
      }
    } else if (state.bgMode === "light") {
      ctx.fillStyle = "#dbe2ef";
      ctx.fillRect(0, 0, cw, ch);
      ctx.fillStyle = "#c7d2e6";
      for (let y = 0; y < ch; y += 20) for (let x = ((y / 20) % 2) * 20; x < cw; x += 40) ctx.fillRect(x, y, 20, 20);
    } else {
      ctx.fillStyle = "#121826";
      ctx.fillRect(0, 0, cw, ch);
      ctx.fillStyle = "#182135";
      for (let y = 0; y < ch; y += 20) for (let x = ((y / 20) % 2) * 20; x < cw; x += 40) ctx.fillRect(x, y, 20, 20);
    }

    // Destination ring if moving to click
    if (state.isMovingToClick) {
      ctx.save();
      ctx.strokeStyle = "rgba(240,184,76,0.85)";
      ctx.lineWidth = 2;
      const r = 8 + Math.sin(animTime * 10) * 3;
      ctx.beginPath();
      ctx.ellipse(state.targetX, state.targetY, r * 1.5, r * 0.75, 0, 0, Math.PI * 2);
      ctx.stroke();
      ctx.restore();
    }

    const isBack = state.dir.endsWith("u");
    const flipX = state.dir.startsWith("r");
    const layers = resolveActiveLayers();
    const isV2Mount = state.mountMode.startsWith("v2:");
    const isV1Mount = state.mountMode.startsWith("v1:");
    const effAction = isV1Mount || isV2Mount
      ? "ride"
      : (state.clickWalk && state.isMovingToClick && state.action === "stand" ? "walk" : state.action);

    // Flying gentle vertical bob
    const flyBobY = effAction === "fly" ? Math.sin(animTime * 4.5) * 6 - 24 : 0;

    // 2. Follow Pet (sorted behind/front by Y)
    const drawPet = () => {
      if (!state.followPetId || !DATA.skins[state.followPetId]) return;
      const petSkin = DATA.skins[state.followPetId];
      const petDist = Math.hypot(state.posX - state.petX, state.posY - state.petY);
      const petMoving = petDist > 92 * (state.zoom / 1.8) || state.action === "walk" || state.isMovingToClick;
      ctx.save();
      ctx.translate(state.petX, state.petY);
      ctx.scale(state.zoom * 0.92, state.zoom * 0.92);
      // subtle ground shadow
      ctx.fillStyle = "rgba(0,0,0,0.28)";
      ctx.beginPath();
      ctx.ellipse(0, 2, 22, 9, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.translate(0, -18);
      drawCompanionSkin(ctx, petSkin, petMoving, isBack, flipX, animTime);
      ctx.restore();
    };

    // 3. Following Qiqi (floats beside player shoulder!)
    const drawQiqi = () => {
      if (!state.qiqiId || !DATA.skins[state.qiqiId]) return;
      const qSkin = DATA.skins[state.qiqiId];
      const qBob = Math.sin(animTime * 3.8 + 1.2) * 5;
      ctx.save();
      ctx.translate(state.qiqiX, state.qiqiY + qBob + flyBobY * 0.5);
      ctx.scale(state.zoom * 0.88, state.zoom * 0.88);
      drawCompanionSkin(ctx, qSkin, state.isMovingToClick || state.action === "walk", isBack, flipX, animTime);
      ctx.restore();
    };

    // Draw player (either on RidePet V2 or direct paperdoll + V1 mount)
    const drawPlayer = () => {
      ctx.save();
      ctx.translate(state.posX, state.posY);
      if (state.showCrosshair) {
        ctx.strokeStyle = "rgba(240,184,76,0.7)";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(-25, 0); ctx.lineTo(25, 0);
        ctx.moveTo(0, -25); ctx.lineTo(0, 25);
        ctx.stroke();
      }
      ctx.scale(state.zoom, state.zoom);

      if (isV2Mount) {
        const key = state.mountMode.slice(3);
        const rp = (DATA.ridepets || []).find(r => r.key === key);
        if (rp) {
          const ridingMoving = state.isMovingToClick || state.action === "walk" || state.action === "ride";
          drawRidePetV2(ctx, rp, layers, ridingMoving, isBack, flipX, animTime);
        }
      } else {
        // Ground shadow if flying (stays on floor while character hovers!)
        if (effAction === "fly" && state.showShadow) {
          ctx.fillStyle = "rgba(0,0,0,0.32)";
          ctx.beginPath();
          ctx.ellipse(0, 2, 22, 8, 0, 0, Math.PI * 2);
          ctx.fill();
        }
        ctx.translate(0, flyBobY - 30); // official ScenePlayer.avatarOffset = (0, -30)
        drawPlayerPaperdoll(ctx, layers, effAction, isBack, flipX, animTime);
      }
      ctx.restore();

      // Player nameplate
      if (state.showNameplate) {
        ctx.save();
        ctx.font = 'bold 13px "Microsoft YaHei", sans-serif';
        ctx.textAlign = "center";
        const label = state.modelType === 1 ? "明星小奥奇 (潮流魔模)" : "经典小奥奇 (初代魔模)";
        ctx.lineWidth = 3.5;
        ctx.strokeStyle = "rgba(6,16,38,0.92)";
        ctx.strokeText(label, state.posX, state.posY + 22);
        ctx.fillStyle = "#fff5d0";
        ctx.fillText(label, state.posX, state.posY + 22);
        ctx.restore();
      }
    };

    if (state.petY < state.posY) { drawPet(); drawQiqi(); drawPlayer(); }
    else { drawQiqi(); drawPlayer(); drawPet(); }
  }

  // Render full page
  function render() {
    const s = DATA.stats || {};
    document.getElementById("metaLine").textContent =
      `已拉取 ${s.rawSwfs || 0} 个官方 Flash SWF · 交互拆包 ${s.unpackedSkins || 0} 皮肤 + ${s.unpackedRidePets || 0} 坐骑 · 历代面板 ${s.renderedPanels || 0} 张 · 生成于 ${DATA.generatedAt || ""}`;

    saveCart(loadCart());

    let html = `
      <div class="kpi-strip">
        <div class="kpi"><div class="k-label">已入库官方 Flash 源文件</div><div class="k-val">${s.rawSwfs || 0} SWF</div><div class="k-sub">paperdoll_all_versions/</div></div>
        <div class="kpi"><div class="k-label">官方全站服装词典</div><div class="k-val">${s.totalClothesCatalog || 0} 件</div><div class="k-sub">经典 ${s.classicCatalog} / 潮流 ${s.popularCatalog} / 通用 ${s.universalCatalog}</div></div>
        <div class="kpi"><div class="k-label">可实时试穿/动作拆包</div><div class="k-val">${s.unpackedSkins || 0} 套部件</div><div class="k-sub">素体 · 套装 · 翅膀 · 豪车 · 奇奇 · 跟随宠</div></div>
        <div class="kpi"><div class="k-label">坐骑全版本 (V1+V2)</div><div class="k-val">${Object.values(DATA.skins).filter(x => x.cat === "ride_v1").length} + ${(DATA.ridepets || []).length}</div><div class="k-sub">V1 经典精灵坐骑 + V2 多层灵骑</div></div>
        <div class="kpi"><div class="k-label">官方飞行装扮表</div><div class="k-val">${s.flyCatalog || 0} 件</div><div class="k-sub">FlyDataConfig.as 实证</div></div>
        <div class="kpi"><div class="k-label">历代官方 UI 面板</div><div class="k-val">${s.renderedPanels || 0} 张</div><div class="k-sub">人物卡7肤 / 更衣室 / 坐骑 / 奇奇</div></div>
      </div>

      <div class="subtabs">
        <button class="${state.subtab === "sandbox" ? "active" : ""}" data-sub="sandbox">🎭 交互试衣与大世界动作沙盒</button>
        <button class="${state.subtab === "panels" ? "active" : ""}" data-sub="panels">🏛️ 官方历代版本面板对比 (${(DATA.panels || []).length})</button>
        <button class="${state.subtab === "versions" ? "active" : ""}" data-sub="versions">🧬 版本演进与「人物」UI 接入设计</button>
        <button class="${state.subtab === "inventory" ? "active" : ""}" data-sub="inventory">📦 全部已拉资产清单</button>
        <span class="spacer"></span>
        <span style="font-size:12px;color:var(--muted);">💡 提示：沙盒中可直接点击地图地面移动人物，测试飞行 / V1&V2 坐骑 / 奇奇与精灵跟随</span>
      </div>
    `;

    if (state.subtab === "sandbox") html += renderSandboxHtml();
    else if (state.subtab === "panels") html += renderPanelsHtml();
    else if (state.subtab === "versions") html += renderVersionsHtml();
    else html += renderInventoryHtml();

    appMain.innerHTML = html;
    bindEvents();
  }

  function renderSandboxHtml() {
    const skinsArr = Object.values(DATA.skins || {});
    const wings = skinsArr.filter(x => x.cat === "wing" || x.canFly).sort((a, b) => a.id - b.id);
    const cars = skinsArr.filter(x => x.cat === "car").sort((a, b) => a.id - b.id);
    const v1Rides = skinsArr.filter(x => x.cat === "ride_v1").sort((a, b) => a.id - b.id);
    const v2Rides = (DATA.ridepets || []).slice().sort((a, b) => a.ver.localeCompare(b.ver) || a.id - b.id);
    const qiqis = skinsArr.filter(x => x.cat === "qiqi").sort((a, b) => a.id - b.id);
    const fpets = skinsArr.filter(x => x.cat === "follow_pet").sort((a, b) => a.id - b.id);
    const modelItems = skinsArr
      .filter(x => (x.cat === "classic" || x.cat === "popular") && x.modelType === state.modelType && x.id >= 5)
      .sort((a, b) => a.id - b.id);

    const activeLayers = resolveActiveLayers();
    const pr = DATA.presets.find(p => p.id === state.presetId);

    return `
      <div class="sandbox-grid">
        <!-- LEFT CONTROLS -->
        <div class="panel-box">
          <div class="panel-head">
            <strong>👗 装扮 · 翅膀 · 坐骑 · 跟随</strong>
            <span class="badge ${state.modelType === 0 ? "b-gold" : "b-purple"}">${state.modelType === 0 ? "经典魔模 V1" : "潮流魔模 V2"}</span>
          </div>
          <div class="panel-body">
            <div class="ctrl-group">
              <div class="ctrl-label"><span>一键套装预设 (含两代魔模)</span><span style="color:var(--gold);">${DATA.presets.length} 套</span></div>
              <select id="selPreset">
                <optgroup label="── 初代经典魔模 (2012–2018 Q版 · 推荐本项目) ──">
                  ${DATA.presets.filter(p => p.model === 0).map(p => `<option value="${esc(p.id)}" ${p.id === state.presetId ? "selected" : ""}>${esc(p.name)}</option>`).join("")}
                </optgroup>
                <optgroup label="── 二代潮流明星魔模 (2018+ 纤细改版) ──">
                  ${DATA.presets.filter(p => p.model === 1).map(p => `<option value="${esc(p.id)}" ${p.id === state.presetId ? "selected" : ""}>${esc(p.name)}</option>`).join("")}
                </optgroup>
              </select>
              <div style="font-size:11.5px;color:var(--muted);">${esc(pr ? pr.desc : "")}</div>
            </div>

            <div class="ctrl-group">
              <div class="ctrl-label"><span>🪽 额外叠加飞行翅膀 / 豪车</span><button class="small" id="btnTryFly">试飞</button></div>
              <select id="selWing">
                <option value="">（无额外叠加，仅用套装自带）</option>
                <optgroup label="── 官方飞行翅膀 / 飞行器 (FlyDataConfig) ──">
                  ${wings.map(w => `<option value="${w.id}" ${String(w.id) === String(state.wingId) ? "selected" : ""}>[${w.id}] ${esc(w.name)}</option>`).join("")}
                </optgroup>
                <optgroup label="── 经典豪车载具 (HAO_CHE) ──">
                  ${cars.map(c => `<option value="${c.id}" ${String(c.id) === String(state.wingId) ? "selected" : ""}>[${c.id}] ${esc(c.name)}</option>`).join("")}
                </optgroup>
              </select>
            </div>

            <div class="ctrl-group">
              <div class="ctrl-label"><span>🐉 坐骑系统对比 (V1 经典精灵 vs V2 灵骑)</span></div>
              <select id="selMount">
                <option value="none" ${state.mountMode === "none" ? "selected" : ""}>（徒步 / 飞行，不骑乘）</option>
                <optgroup label="── V1 初代经典精灵坐骑 (2013-2016 · 27只) ──">
                  ${v1Rides.map(r => `<option value="v1:${r.id}" ${state.mountMode === "v1:" + r.id ? "selected" : ""}>[V1] ${esc(r.name)} (a${r.id})</option>`).join("")}
                </optgroup>
                <optgroup label="── V2 二代灵骑多层动画 (2018+ · Seat矩阵) ──">
                  ${v2Rides.map(r => `<option value="v2:${esc(r.key)}" ${state.mountMode === "v2:" + r.key ? "selected" : ""}>[${r.ver.toUpperCase()}] ${esc(r.name)} (#${r.id})</option>`).join("")}
                </optgroup>
              </select>
            </div>

            <div class="ctrl-group">
              <div class="ctrl-label"><span>🤖 身边跟随的奇奇 (Robot)</span></div>
              <select id="selQiqi">
                <option value="">（隐藏跟随奇奇）</option>
                ${qiqis.map(q => `<option value="${q.id}" ${String(q.id) === String(state.qiqiId) ? "selected" : ""}>${esc(q.name)} (a0${q.id})</option>`).join("")}
              </select>
            </div>

            <div class="ctrl-group">
              <div class="ctrl-label"><span>🐾 大世界跟随精灵 (PetFollow)</span></div>
              <select id="selFollowPet">
                <option value="">（无跟随精灵）</option>
                ${fpets.map(p => `<option value="${p.id}" ${String(p.id) === String(state.followPetId) ? "selected" : ""}>${esc(p.name)} (pet#${p.id - 20000})</option>`).join("")}
              </select>
            </div>

            <div class="ctrl-group">
              <div class="ctrl-label"><span>单件自由穿脱 (${modelItems.length} 件可用)</span></div>
              <div class="chip-list" id="clothChips">
                ${modelItems.map(it => {
                  const on = state.equipped.has(it.id);
                  return `<div class="item-chip ${on ? "on" : ""}" data-cid="${it.id}">
                    <span>${on ? "✓ " : ""}${esc(it.name)}</span>
                    <span class="sub">${esc(it.avatarTypeCn)} #${it.id}</span>
                  </div>`;
                }).join("")}
              </div>
            </div>
          </div>
        </div>

        <!-- CENTER STAGE -->
        <div class="panel-box">
          <div class="stage-toolbar">
            <div class="btn-row" style="flex:0 1 auto;">
              ${Object.entries(ACTION_SPEC).map(([k, v]) =>
                `<button class="small ${state.action === k ? "active" : ""}" data-act="${k}">${v.label}</button>`
              ).join("")}
            </div>
            <div class="btn-row" style="flex:0 1 auto;">
              <button class="small ${state.dir === "ld" ? "active" : ""}" data-dir="ld">↙ 左下</button>
              <button class="small ${state.dir === "rd" ? "active" : ""}" data-dir="rd">↘ 右下</button>
              <button class="small ${state.dir === "lu" ? "active" : ""}" data-dir="lu">↖ 左上</button>
              <button class="small ${state.dir === "ru" ? "active" : ""}" data-dir="ru">↗ 右上</button>
            </div>
            <button class="small" id="btnPlayPause">${state.playing ? "⏸ 暂停" : "▶ 播放"}</button>
            <select id="selBg" title="切换预览背景">
              ${(DATA.bgMaps || []).map(m => `<option value="${esc(m.id)}" ${state.bgMode === m.id ? "selected" : ""}>场景 · ${esc(m.name)}</option>`).join("")}
              <option value="dark" ${state.bgMode === "dark" ? "selected" : ""}>深色棋盘格</option>
              <option value="light" ${state.bgMode === "light" ? "selected" : ""}>浅色棋盘格</option>
            </select>
            <select id="selZoom" title="缩放倍率">
              ${[1, 1.4, 1.8, 2.2, 2.8].map(z => `<option value="${z}" ${state.zoom === z ? "selected" : ""}>${z}×</option>`).join("")}
            </select>
          </div>
          <div class="stage-wrap">
            <canvas id="pdCanvas"></canvas>
            <div class="stage-hud-overlay">
              <span class="stage-pill">动作: ${ACTION_SPEC[state.action]?.label || state.action} (${state.dir})</span>
              <span class="stage-pill">激活图层: ${activeLayers.length} 层</span>
              ${state.mountMode !== "none" ? `<span class="stage-pill" style="border-color:var(--green);color:var(--green);">骑乘中: ${esc(state.mountMode)}</span>` : ""}
              ${state.action === "fly" ? `<span class="stage-pill" style="border-color:var(--blue);color:var(--blue);">飞行悬停态 (Row 8/9)</span>` : ""}
            </div>
          </div>
          <div class="stage-toolbar" style="justify-content:space-between;">
            <div style="display:flex;gap:12px;flex-wrap:wrap;align-items:center;">
              <label><input type="checkbox" id="chkClickWalk" ${state.clickWalk ? "checked" : ""}>点击画布实景移动</label>
              <label><input type="checkbox" id="chkShadow" ${state.showShadow ? "checked" : ""}>官方阴影 (a000002)</label>
              <label><input type="checkbox" id="chkNameplate" ${state.showNameplate ? "checked" : ""}>角色名牌</label>
              <label><input type="checkbox" id="chkCrosshair" ${state.showCrosshair ? "checked" : ""}>脚底锚点十字</label>
            </div>
            <button class="small" id="btnCenterChar">⌖ 居中复位</button>
          </div>
        </div>

        <!-- RIGHT LAYER INSPECTOR -->
        <div class="panel-box sandbox-right">
          <div class="panel-head">
            <strong>🧬 官方 63 层 SkinPosInfo 解剖</strong>
            <button class="small" id="btnResetLayers">全显</button>
          </div>
          <div class="panel-body">
            <div style="font-size:11.5px;color:var(--muted);">
              严格遵循官方 <code>SceneAvatarProxy.showSkins()</code> 绘制序：<b>Z=62 (最底层背景/阴影) → Z=0 (最顶层光效/封面)</b>。点击图层可单独隐藏排查遮挡关系：
            </div>
            <div class="chip-list" style="max-height:460px;">
              ${activeLayers.slice().reverse().map(lay => {
                const hid = state.hiddenPos.has(lay.pos);
                const posCode = POS_NAME_BY_ID[lay.pos] || ("POS_" + lay.pos);
                const posCn = POS_CN[lay.pos] || posCode;
                return `<div class="layer-row ${hid ? "hidden-layer" : ""}" data-toggle-pos="${lay.pos}" style="cursor:pointer;" title="点击切换该层显隐 · ${esc(posCode)}">
                  <span class="layer-z">${lay.pos}</span>
                  <div style="flex:1;min-width:0;">
                    <div style="font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${hid ? "🚫 " : ""}${esc(posCn)} · ${esc(lay.skin.name)}</div>
                    <div style="font-size:10.5px;color:var(--muted);font-family:Consolas,monospace;">${esc(lay.part.no)} (${esc(posCode)})</div>
                  </div>
                </div>`;
              }).join("")}
            </div>
            <div style="border-top:1px solid var(--border);padding-top:8px;display:flex;gap:6px;">
              <button class="small primary" style="flex:1;" id="btnCartPreset">+ 把当前搭配加入选品单</button>
            </div>
          </div>
        </div>
      </div>
    `;
  }

  function renderPanelsHtml() {
    const sections = [
      ["all", "全部面板"],
      ["usercard", "👤 人物主面板 UserCard (含7套皮肤)"],
      ["dressroom", "👗 更衣室 & 服装店 (现役/初代)"],
      ["ride", "🐉 坐骑 UI (V1 初代 vs V2 灵骑)"],
      ["qiqi", "🤖 奇奇助手 (V1 / 2018 / 跟随换装)"],
      ["follow_mood", "🐾 精灵跟随 / 表情 / 高清立绘"],
    ];
    const q = state.panelSearch.trim().toLowerCase();
    const list = (DATA.panels || []).filter(p => {
      if (state.panelSec !== "all" && p.section !== state.panelSec) return false;
      if (q && !(p.title + " " + p.subtitle + " " + p.version + " " + p.note + " " + p.swfRel).toLowerCase().includes(q)) return false;
      return true;
    });

    return `
      <div class="toolbar">
        ${sections.map(([k, lbl]) =>
          `<button class="small ${state.panelSec === k ? "active" : ""}" data-psec="${k}">${lbl}</button>`
        ).join("")}
        <input type="text" id="inpPanelSearch" placeholder="搜索面板名/版本号/SWF..." value="${esc(state.panelSearch)}" style="margin-left:auto;min-width:210px;" />
        <select id="selPanelBg">
          <option value="bg-dark-check" ${state.panelBg === "bg-dark-check" ? "selected" : ""}>暗棋盘底</option>
          <option value="bg-light-check" ${state.panelBg === "bg-light-check" ? "selected" : ""}>浅棋盘底</option>
          <option value="bg-aoqi-blue" ${state.panelBg === "bg-aoqi-blue" ? "selected" : ""}>奥奇深蓝底</option>
        </select>
      </div>
      <div class="panel-grid">
        ${list.map((p, idx) => `
          <div class="p-card">
            <div class="p-thumb ${state.panelBg}" data-lb-idx="${idx}">
              <span class="badge b-gold tl">${esc(p.version)}</span>
              <img src="${esc(p.src)}" loading="lazy" alt="${esc(p.title)}" />
              <span class="br">${p.w}×${p.h} · ${p.kb}KB</span>
            </div>
            <div class="p-body">
              <div class="p-title">${esc(p.title)}</div>
              <div class="p-sub">${esc(p.subtitle)}</div>
              <div class="p-note">${esc(p.note)}</div>
              <div class="p-foot">
                <button class="small" data-copy="${esc(p.swfRel)}">复制路径</button>
                <button class="small primary" data-cart-panel="${idx}">+ 选品单</button>
              </div>
            </div>
          </div>
        `).join("")}
      </div>
    `;
  }

  function renderVersionsHtml() {
    return `
      <div class="ver-section" style="border-color:rgba(240,184,76,0.45);background:linear-gradient(135deg,#18233a 0%,#121a2b 100%);">
        <h3>🎯 针对「把纸片人系统放到主面板『人物』UI」的架构建议（基于官方 Flash 反编译实证）</h3>
        <div class="ver-cards">
          <div class="ver-card">
            <div class="vh"><strong>1. 入口位置 100% 正统</strong><span class="badge b-green">强烈推荐</span></div>
            <div class="vk">ControlBarX.as → btnUsercard ("人物") → IUserCardService</div>
            <p>官方底栏正中偏右（精灵按钮左侧）的 <code>btn_usercard</code> 就是「人物」面板入口！当前项目 HUD 已摆好该按钮（<code>cb_btn_usercard.png</code>），只需在 <code>MainHudController</code> 为它接上 <code>CharacterPanelController</code>，无需破坏任何现有底栏布局。</p>
          </div>
          <div class="ver-card">
            <div class="vh"><strong>2. 面板做减法收口（四合一）</strong><span class="badge b-gold">单机重制最优</span></div>
            <div class="vk">左：实时 2D 纸片人舞台 + 动作预览　｜　右：4 页签</div>
            <p>建议参考官方 <code>usercard_res</code> + <code>usercard_skin_1</code>（经典形象），左侧常驻展示当前纸片人（支持旋转/试穿/试飞/骑乘预览），右侧整合 <b>① 装扮衣柜</b>（经典魔模服装+翅膀+豪车）、<b>② 坐骑</b>（优先 V1 经典 27 精灵坐骑，预留 V2 灵骑）、<b>③ 伙伴跟随</b>（奇奇 6 形态切换 + 跟随精灵开关）、<b>④ 档案与称号</b>（昵称/头像框/称号/战绩）。</p>
          </div>
          <div class="ver-card">
            <div class="vh"><strong>3. 魔模时代口径选型</strong><span class="badge b-blue">与 1.0 经典时代对齐</span></div>
            <div class="vk">CLASSICAL_MODEL (0) 优先 · 避开早期混穿割裂</div>
            <p>本项目定位「经典基础属性时代（无神属）」，大世界场景与 120 宠画风均为 2012–2014 经典比例。建议 <b>默认采用 V1 经典魔模（a000006/a000007 + 2012–2015 经典装扮与飞行翅膀）+ V1 精灵坐骑（黄金圣龙等 27 只）</b>；由于底层已完整解析 <code>SkinPosInfo(63层)</code> 与 <code>RidePet Seat</code>，未来可随时平滑开启潮流魔模与 V2 灵骑。</p>
          </div>
        </div>
      </div>

      ${(DATA.versionsGuide || []).map(sec => `
        <div class="ver-section">
          <h3>${esc(sec.domain)}</h3>
          <div class="ver-cards">
            ${sec.versions.map(v => `
              <div class="ver-card">
                <div class="vh"><strong>${esc(v.ver)}</strong><span class="badge b-gold">${esc(v.count)}</span></div>
                <div class="vk">${esc(v.key)}</div>
                <p>${esc(v.desc)}</p>
              </div>
            `).join("")}
          </div>
        </div>
      `).join("")}
    `;
  }

  function renderInventoryHtml() {
    const rows = [];
    for (const sk of Object.values(DATA.skins || {})) {
      rows.push({
        cat: sk.cat,
        id: "a" + String(sk.id).padStart(6, "0"),
        name: sk.name,
        meta: `${sk.avatarTypeCn} · ${sk.parts.length} 层 · ${sk.modelType === 1 ? "潮流魔模" : "经典/通用"}${sk.canFly ? " · 可飞" : ""}`,
        swfRel: sk.swfRel,
        thumb: sk.sheet,
      });
    }
    for (const rp of (DATA.ridepets || [])) {
      rows.push({
        cat: "ride_v2",
        id: rp.key,
        name: rp.name,
        meta: `RidePet ${rp.ver.toUpperCase()} · ${Object.keys(rp.actions).length} 动作 · 含 Seat 矩阵`,
        swfRel: rp.swfRel,
        thumb: Object.values(rp.sheets)[0] || "",
      });
    }
    for (const p of (DATA.panels || [])) {
      rows.push({
        cat: "panel_" + p.section,
        id: p.version,
        name: p.title,
        meta: `${p.subtitle} (${p.w}×${p.h}, ${p.kb}KB)`,
        swfRel: p.swfRel,
        thumb: p.src,
      });
    }

    const q = state.invSearch.trim().toLowerCase();
    const filtered = rows.filter(r => {
      if (state.invCat !== "all" && r.cat !== state.invCat) return false;
      if (q && !(r.name + " " + r.id + " " + r.meta + " " + r.swfRel).toLowerCase().includes(q)) return false;
      return true;
    });

    const catLabels = [
      ["all", `全部 (${rows.length})`],
      ["classic", "经典魔模装扮"],
      ["popular", "潮流魔模装扮"],
      ["wing", "飞行翅膀"],
      ["car", "豪车载具"],
      ["ride_v1", "V1 经典精灵坐骑"],
      ["ride_v2", "V2 灵骑动画"],
      ["qiqi", "奇奇跟随皮肤"],
      ["follow_pet", "跟随精灵"],
      ["panel_usercard", "人物主面板 UI"],
      ["panel_dressroom", "更衣室/服装店 UI"],
      ["panel_ride", "坐骑 UI"],
      ["panel_qiqi", "奇奇 UI"],
    ];

    return `
      <div class="toolbar">
        <select id="selInvCat">
          ${catLabels.map(([k, l]) => `<option value="${k}" ${state.invCat === k ? "selected" : ""}>${l}</option>`).join("")}
        </select>
        <input type="text" id="inpInvSearch" placeholder="按名称 / ID / SWF 路径筛选..." value="${esc(state.invSearch)}" style="min-width:260px;" />
        <span style="margin-left:auto;font-size:12px;color:var(--muted);">当前显示 ${filtered.length} / ${rows.length} 项</span>
      </div>
      <table class="inv-tbl">
        <thead><tr><th style="width:110px;">分类</th><th style="width:110px;">编号/版本</th><th>名称</th><th>结构说明</th><th>原始 SWF 路径</th><th style="width:150px;">操作</th></tr></thead>
        <tbody>
          ${filtered.slice(0, 220).map((r, i) => `
            <tr>
              <td><span class="badge b-blue">${esc(r.cat)}</span></td>
              <td><code>${esc(r.id)}</code></td>
              <td><strong>${esc(r.name)}</strong></td>
              <td style="color:var(--muted);">${esc(r.meta)}</td>
              <td><code class="path">${esc(r.swfRel)}</code></td>
              <td>
                <button class="small" data-copy="${esc(r.swfRel)}">复制</button>
                <button class="small primary" data-cart-inv="${i}">+ 选品</button>
              </td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;
  }

  function bindEvents() {
    document.querySelectorAll("[data-sub]").forEach(btn => {
      btn.onclick = () => { state.subtab = btn.dataset.sub; render(); };
    });

    if (state.subtab === "sandbox") {
      const selPreset = document.getElementById("selPreset");
      if (selPreset) selPreset.onchange = () => { applyPreset(selPreset.value); render(); };

      const selWing = document.getElementById("selWing");
      if (selWing) selWing.onchange = () => { state.wingId = selWing.value; render(); };

      const btnTryFly = document.getElementById("btnTryFly");
      if (btnTryFly) btnTryFly.onclick = () => {
        if (!hasFlyingGear()) state.wingId = "296"; // 凌云凝空翅膀
        state.mountMode = "none";
        state.action = "fly";
        render();
      };

      const selMount = document.getElementById("selMount");
      if (selMount) selMount.onchange = () => {
        state.mountMode = selMount.value;
        if (state.mountMode !== "none") state.action = "ride";
        else if (state.action === "ride") state.action = "walk";
        render();
      };

      const selQiqi = document.getElementById("selQiqi");
      if (selQiqi) selQiqi.onchange = () => { state.qiqiId = selQiqi.value; render(); };

      const selFollowPet = document.getElementById("selFollowPet");
      if (selFollowPet) selFollowPet.onchange = () => { state.followPetId = selFollowPet.value; render(); };

      document.querySelectorAll("[data-cid]").forEach(el => {
        el.onclick = () => {
          const cid = Number(el.dataset.cid);
          if (state.equipped.has(cid)) state.equipped.delete(cid);
          else state.equipped.add(cid);
          render();
        };
      });

      document.querySelectorAll("[data-act]").forEach(btn => {
        btn.onclick = () => {
          state.action = btn.dataset.act;
          if (state.action === "fly" && state.mountMode !== "none") state.mountMode = "none";
          render();
        };
      });
      document.querySelectorAll("[data-dir]").forEach(btn => {
        btn.onclick = () => { state.dir = btn.dataset.dir; render(); };
      });
      const btnPlay = document.getElementById("btnPlayPause");
      if (btnPlay) btnPlay.onclick = () => { state.playing = !state.playing; render(); };

      const selBg = document.getElementById("selBg");
      if (selBg) selBg.onchange = () => { state.bgMode = selBg.value; };
      const selZoom = document.getElementById("selZoom");
      if (selZoom) selZoom.onchange = () => { state.zoom = Number(selZoom.value); };

      const chkCW = document.getElementById("chkClickWalk");
      if (chkCW) chkCW.onchange = () => { state.clickWalk = chkCW.checked; };
      const chkSh = document.getElementById("chkShadow");
      if (chkSh) chkSh.onchange = () => { state.showShadow = chkSh.checked; render(); };
      const chkNp = document.getElementById("chkNameplate");
      if (chkNp) chkNp.onchange = () => { state.showNameplate = chkNp.checked; };
      const chkCh = document.getElementById("chkCrosshair");
      if (chkCh) chkCh.onchange = () => { state.showCrosshair = chkCh.checked; };

      const btnCenter = document.getElementById("btnCenterChar");
      if (btnCenter) btnCenter.onclick = () => {
        const c = document.getElementById("pdCanvas");
        const r = c ? c.getBoundingClientRect() : { width: 860, height: 540 };
        state.posX = state.targetX = r.width / 2;
        state.posY = state.targetY = r.height * 0.62;
      };

      const btnResetLayers = document.getElementById("btnResetLayers");
      if (btnResetLayers) btnResetLayers.onclick = () => { state.hiddenPos.clear(); render(); };

      document.querySelectorAll("[data-toggle-pos]").forEach(el => {
        el.onclick = () => {
          const p = Number(el.dataset.togglePos);
          if (state.hiddenPos.has(p)) state.hiddenPos.delete(p);
          else state.hiddenPos.add(p);
          render();
        };
      });

      const btnCartPreset = document.getElementById("btnCartPreset");
      if (btnCartPreset) btnCartPreset.onclick = () => {
        const pr = DATA.presets.find(p => p.id === state.presetId);
        addToCart({
          name: `纸片人组合: ${pr ? pr.name : "自定义"} (坐骑=${state.mountMode}, 奇奇=${state.qiqiId || "无"})`,
          relPath: `LocalAssets/raw/aoqi-flash/paperdoll_all_versions/ (items=${Array.from(state.equipped).join(",")})`,
          tag: "🚀 下一步开发",
          note: `动作=${state.action}, 翅膀=${state.wingId || "默认"}, 跟随宠=${state.followPetId || "无"}`,
        });
      };

      const canvas = document.getElementById("pdCanvas");
      if (canvas) {
        const rect = canvas.getBoundingClientRect();
        if (state.posX > rect.width - 20 || state.posX < 20) {
          state.posX = state.targetX = rect.width / 2;
          state.posY = state.targetY = rect.height * 0.62;
        }
        canvas.onclick = (e) => {
          if (!state.clickWalk) return;
          const r = canvas.getBoundingClientRect();
          state.targetX = Math.max(40, Math.min(r.width - 40, e.clientX - r.left));
          state.targetY = Math.max(80, Math.min(r.height - 30, e.clientY - r.top));
        };
      }
    }

    if (state.subtab === "panels") {
      document.querySelectorAll("[data-psec]").forEach(btn => {
        btn.onclick = () => { state.panelSec = btn.dataset.psec; render(); };
      });
      const inp = document.getElementById("inpPanelSearch");
      if (inp) inp.oninput = () => { state.panelSearch = inp.value; render(); };
      const sbg = document.getElementById("selPanelBg");
      if (sbg) sbg.onchange = () => { state.panelBg = sbg.value; render(); };

      const q = state.panelSearch.trim().toLowerCase();
      const visibleList = (DATA.panels || []).filter(p => {
        if (state.panelSec !== "all" && p.section !== state.panelSec) return false;
        if (q && !(p.title + " " + p.subtitle + " " + p.version + " " + p.note + " " + p.swfRel).toLowerCase().includes(q)) return false;
        return true;
      });
      document.querySelectorAll("[data-lb-idx]").forEach(el => {
        el.onclick = () => {
          const p = visibleList[Number(el.dataset.lbIdx)];
          if (p) openLightbox(`${p.version} · ${p.title}`, p.src, p.swfRel, p.note);
        };
      });
      document.querySelectorAll("[data-cart-panel]").forEach(el => {
        el.onclick = () => {
          const p = visibleList[Number(el.dataset.cartPanel)];
          if (p) addToCart({ name: `${p.version} · ${p.title}`, relPath: p.swfRel, thumb: p.src, note: p.note });
        };
      });
    }

    if (state.subtab === "inventory") {
      const sc = document.getElementById("selInvCat");
      if (sc) sc.onchange = () => { state.invCat = sc.value; render(); };
      const inp = document.getElementById("inpInvSearch");
      if (inp) inp.oninput = () => { state.invSearch = inp.value; render(); };

      const allRows = [];
      for (const sk of Object.values(DATA.skins || {})) {
        allRows.push({ cat: sk.cat, id: "a" + String(sk.id).padStart(6, "0"), name: sk.name, meta: `${sk.avatarTypeCn} · ${sk.parts.length} 层`, swfRel: sk.swfRel, thumb: sk.sheet });
      }
      for (const rp of (DATA.ridepets || [])) {
        allRows.push({ cat: "ride_v2", id: rp.key, name: rp.name, meta: `RidePet ${rp.ver.toUpperCase()}`, swfRel: rp.swfRel, thumb: Object.values(rp.sheets)[0] || "" });
      }
      for (const p of (DATA.panels || [])) {
        allRows.push({ cat: "panel_" + p.section, id: p.version, name: p.title, meta: p.subtitle, swfRel: p.swfRel, thumb: p.src });
      }
      const q = state.invSearch.trim().toLowerCase();
      const visibleInv = allRows.filter(r => {
        if (state.invCat !== "all" && r.cat !== state.invCat) return false;
        if (q && !(r.name + " " + r.id + " " + r.meta + " " + r.swfRel).toLowerCase().includes(q)) return false;
        return true;
      }).slice(0, 220);

      document.querySelectorAll("[data-cart-inv]").forEach(btn => {
        btn.onclick = () => {
          const r = visibleInv[Number(btn.dataset.cartInv)];
          if (r) addToCart({ title: `[${r.id}] ${r.name}`, relPath: r.swfRel, thumb: r.thumb, note: r.meta, layer: "纸片人 · " + r.cat });
        };
      });
    }

    document.querySelectorAll("[data-copy]").forEach(el => {
      el.onclick = () => copyText(el.dataset.copy);
    });
  }

  // Initialize with a rich classic preset
  applyPreset(DATA.presets.some(p => p.id === "classic_suit_84") ? "classic_suit_84" : (DATA.presets[1]?.id || DATA.presets[0]?.id));
  render();
  if (!rafId) rafId = requestAnimationFrame(tick);
})();
