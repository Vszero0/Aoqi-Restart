(function () {
  "use strict";

  const DATA = window.AOQI_CHALLENGE_HUB;
  if (!DATA) {
    document.getElementById("appMain").innerHTML =
      '<div style="padding:30px;color:#f87171;">未能加载 ./data/challenge_index.js，请先运行 build_challenge_hub.py 或 build_asset_hub.py。</div>';
    return;
  }

  const CART_KEY = "aoqi_asset_hub_cart_v1";
  const REG = new Map();
  let regSeq = 0;
  function reg(obj) {
    const id = "c" + (++regSeq);
    REG.set(id, obj);
    return id;
  }

  const state = {
    sub: "five_kings",
    heroIdx: {},
    krPage: 1,
    krShowRec: false,
    mgTier: "all",
    formGroup: "all",
    formQuery: "",
    swfGroup: "all",
    swfOnlyVisual: true,
    swfQuery: "",
  };

  function esc(s) {
    return String(s ?? "").replace(/[&<>"']/g, m => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[m]));
  }
  function loadCart() {
    try { return JSON.parse(localStorage.getItem(CART_KEY) || "[]"); } catch { return []; }
  }
  function syncCartCount() {
    document.getElementById("cartCount").textContent = loadCart().length;
  }
  function toast(msg) {
    const el = document.getElementById("toast");
    el.textContent = msg;
    el.classList.add("show");
    clearTimeout(toast._t);
    toast._t = setTimeout(() => el.classList.remove("show"), 2200);
  }
  function copyText(txt) {
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(txt).then(() => toast("已复制到剪贴板")).catch(() => fallbackCopy(txt));
    } else {
      fallbackCopy(txt);
    }
  }
  function fallbackCopy(txt) {
    const ta = document.createElement("textarea");
    ta.value = txt;
    ta.style.position = "fixed";
    ta.style.opacity = "0";
    document.body.appendChild(ta);
    ta.select();
    try { document.execCommand("copy"); toast("已复制到剪贴板"); } catch { toast("复制失败"); }
    document.body.removeChild(ta);
  }

  function addToCart(item) {
    const cart = loadCart();
    if (cart.some(c => c.key === item.key)) {
      toast("已在选品单中");
      return;
    }
    cart.push({
      key: item.key,
      title: item.title,
      relPath: item.relPath,
      layer: item.layer || "挑战系统",
      dim: item.dim || "",
      thumb: item.thumb || "",
      tag: item.tag || "🚀 下一步开发",
      note: item.note || "",
    });
    try { localStorage.setItem(CART_KEY, JSON.stringify(cart)); } catch {}
    syncCartCount();
    toast("已加入选品单：" + item.title);
  }

  window.chAddCart = id => { const o = REG.get(id); if (o) addToCart(o); };
  window.chCopy = id => { const o = REG.get(id); if (o) copyText(o.copyText || o.relPath); };
  window.chOpenLb = id => { const o = REG.get(id); if (o) openLightbox(o); };
  window.chSetHero = (topicId, idx) => { state.heroIdx[topicId] = idx; render(); };

  // Lightbox
  let lbZoom = false;
  let lbObj = null;
  function openLightbox(obj) {
    lbObj = obj;
    lbZoom = false;
    document.getElementById("lbTitle").textContent = obj.title || "资产预览";
    document.getElementById("lbBody").innerHTML = `
      <div style="display:flex;gap:6px;flex-wrap:wrap;align-items:center;">
        <span class="badge b-gold">${esc(obj.layer || "挑战系统")}</span>
        ${obj.dim ? `<span class="badge b-blue">${esc(obj.dim)}</span>` : ""}
      </div>
      <div class="lightbox-stage">
        ${obj.src ? `<img id="lbImg" src="${esc(obj.src)}" />` : '<div style="color:var(--muted);">无缩略图</div>'}
      </div>
      <div style="display:flex;gap:8px;align-items:center;flex-wrap:wrap;background:var(--card);padding:10px;border-radius:8px;border:1px solid var(--border);">
        <code class="path" style="flex:1;">${esc(obj.relPath || "")}</code>
        <button class="small" onclick="navigator.clipboard?.writeText('${esc(obj.relPath || "")}')">复制路径</button>
        <button class="primary small" id="lbAddBtn">+ 加入选品单</button>
      </div>
    `;
    document.getElementById("lbAddBtn").onclick = () => addToCart({
      key: obj.key || obj.relPath,
      title: obj.title,
      relPath: obj.relPath,
      layer: obj.layer || "挑战系统",
      dim: obj.dim || "",
      thumb: obj.src || "",
      tag: "🚀 下一步开发",
    });
    document.getElementById("lightboxModal").classList.add("open");
  }
  document.getElementById("lbCloseBtn").onclick = () => document.getElementById("lightboxModal").classList.remove("open");
  document.getElementById("lightboxModal").onclick = e => { if (e.target.id === "lightboxModal") document.getElementById("lightboxModal").classList.remove("open"); };
  document.getElementById("lbZoomBtn").onclick = () => {
    lbZoom = !lbZoom;
    const img = document.getElementById("lbImg");
    if (img) img.classList.toggle("zoom2", lbZoom);
  };

  // Header metadata
  const s = DATA.summary;
  document.getElementById("metaLine").textContent =
    `挑战系统专题 · 快照 ${DATA.generatedAt} · 已拉 ${s.totalSwfs} 个官方 SWF（${s.bakedPreviews} 张面板预览）· 提取 ${s.officialFormations} 套官方 9 宫格敌阵`;

  // Helper: render a 3x3 tactical formation card
  function renderGrid3x3(slots) {
    const bySlot = {};
    (slots || []).forEach(sl => { bySlot[sl.slot] = sl; });
    const isBoss = (slots || []).length === 1;
    let html = '<div class="grid3x3">';
    for (let i = 1; i <= 9; i++) {
      const p = bySlot[i];
      if (!p) {
        html += `<div class="grid-cell"><span class="cell-slot">${i}</span><span style="color:#30405f;font-size:11px;">空</span></div>`;
      } else {
        const dotCls = p.status === "active" ? "dot-active" : (p.status === "raw" ? "dot-raw" : "dot-remote");
        const stTip = p.status === "active" ? "现役已入包" : (p.status === "raw" ? "冷库已有动作" : "待拉取动作");
        html += `
          <div class="grid-cell filled ${isBoss ? "boss" : ""}" title="${esc(p.name)} (#${p.petId}) Lv.${p.lv} · ${stTip}">
            <span class="cell-slot">${i}</span>
            <span class="cell-dot ${dotCls}" title="${stTip}"></span>
            ${p.avatar ? `<img class="cell-av" loading="lazy" src="${esc(p.avatar)}" />` : `<div class="cell-av" style="display:flex;align-items:center;justify-content:center;font-size:11px;color:var(--muted);">#${p.petId}</div>`}
            <div class="cell-name">${esc(p.name)}</div>
            <div class="cell-meta">#${p.petId} · Lv.${p.lv}</div>
          </div>
        `;
      }
    }
    html += "</div>";
    return html;
  }

  function renderFormationCard(f) {
    const modeBadge = f.mode === "giant_boss"
      ? '<span class="badge b-red">单体大BOSS</span>'
      : f.mode === "boss_buster_ref"
        ? '<span class="badge b-purple">BOSS克星官方样板</span>'
        : '<span class="badge b-green">5v5 敌方阵容</span>';
    const eraBadge = f.era === "ref_2017"
      ? '<span class="badge b-amber">2017参考</span>'
      : f.era === "late_2015"
        ? '<span class="badge b-blue">2015进阶</span>'
        : '<span class="badge b-gold">经典期</span>';
    const activeCnt = (f.slots || []).filter(x => x.status === "active").length;
    const totalCnt = (f.slots || []).length;
    const jsonExport = JSON.stringify({
      id: f.id,
      title: f.title,
      formationId: f.formationId,
      formationName: f.formationName,
      power: f.power,
      bossHp: f.bossHp || undefined,
      slots: f.slots.map(x => ({ slot: x.slot, officialPetId: x.petId, name: x.name, level: x.lv })),
    }, null, 2);
    const rid = reg({
      key: "form:" + f.id,
      title: f.title,
      relPath: f.sourceFile,
      copyText: jsonExport,
      layer: "官方敌方阵容",
      dim: `${f.formationName} (${totalCnt}宠)`,
      thumb: (f.slots[0] && f.slots[0].avatar) || "",
      tag: "🚀 下一步开发",
    });
    return `
      <div class="form-card">
        <div style="display:flex;justify-content:space-between;align-items:flex-start;gap:8px;">
          <div>
            <div style="font-weight:700;font-size:13.5px;">${esc(f.title)}</div>
            <div style="font-size:11.5px;color:var(--muted);">${esc(f.sourceGroup)}</div>
          </div>
          <div style="display:flex;gap:4px;flex-wrap:wrap;justify-content:flex-end;">
            ${eraBadge} ${modeBadge}
          </div>
        </div>
        <div style="display:flex;gap:8px;flex-wrap:wrap;font-size:12px;color:var(--muted);">
          <span>阵型：<b style="color:var(--gold);">${esc(f.formationName)}</b></span>
          ${f.power ? `<span>参考战力：<b>${f.power.toLocaleString()}</b></span>` : ""}
          ${f.bossHp ? `<span>BOSS血量：<b style="color:var(--red);">${(f.bossHp / 10000).toLocaleString()}万</b></span>` : ""}
          <span>现役入包：<b style="color:${activeCnt === totalCnt ? "var(--green)" : "var(--amber)"};">${activeCnt}/${totalCnt}</b></span>
        </div>
        ${renderGrid3x3(f.slots)}
        <div style="font-size:11.5px;color:#b8c9e8;">${esc(f.note)}</div>
        <div class="card-foot">
          <button class="small" onclick="chCopy('${rid}')">📋 复制阵容 JSON</button>
          <button class="small" onclick="chAddCart('${rid}')">+ 加入选品单</button>
        </div>
      </div>
    `;
  }

  // Helper: render a rich Topic Card (used by Five Kings & Classic Pets)
  function renderTopicCard(t) {
    const previews = t.previews || [];
    const hi = Math.min(state.heroIdx[t.id] || 0, Math.max(0, previews.length - 1));
    const cur = previews[hi] || null;
    const heroRid = cur ? reg({
      key: cur.relPath,
      title: `${t.title} — ${cur.label}`,
      relPath: cur.relPath,
      layer: "挑战面板预览",
      dim: cur.w ? `${cur.w}×${cur.h}` : `${cur.kb} KB`,
      src: cur.src,
    }) : null;
    const topicRid = reg({
      key: "topic:" + t.id,
      title: t.title,
      relPath: (t.swfs || [])[0] || t.id,
      layer: "挑战专题",
      dim: t.era,
      thumb: cur ? cur.src : (t.rewardPet?.avatar || ""),
      tag: "🚀 下一步开发",
      note: `首批接入候选：${t.title}`,
    });

    const linkedForms = (t.formationIds || [])
      .map(fid => DATA.formations.find(x => x.id === fid))
      .filter(Boolean);

    const priorityCls = t.priority.includes("首选") ? "b-green" : (t.priority.includes("推荐") || t.priority.includes("标杆") ? "b-gold" : "b-gray");

    return `
      <div class="topic-card">
        <div class="topic-head">
          <div class="topic-head-left">
            ${t.rewardPet?.avatar ? `<img class="pet-av" src="${esc(t.rewardPet.avatar)}" />` : ""}
            <div>
              <div class="topic-title">${esc(t.title)}</div>
              <div class="topic-sub">${esc(t.subtitle)} · ${esc(t.era)} ${t.bossFaceId ? `· 大BOSS外观 faceId=${t.bossFaceId}` : ""}</div>
            </div>
          </div>
          <div class="topic-badges">
            <span class="badge ${priorityCls}">${esc(t.priority)}</span>
            ${t.hasOfficialFormation ? '<span class="badge b-green">✅ 含官方敌阵</span>' : '<span class="badge b-amber">⚠ 敌阵需参考攻略</span>'}
            ${t.hasGiantBoss ? '<span class="badge b-red">👹 含大BOSS关</span>' : '<span class="badge b-blue">⚔️ 纯破阵/收集</span>'}
            ${t.hasMinigame ? '<span class="badge b-purple">🎮 含内嵌小游戏</span>' : ""}
            <button class="small primary" onclick="chAddCart('${topicRid}')">+ 选定试跑</button>
          </div>
        </div>
        <div class="topic-body">
          <div>
            ${cur ? `
              <div class="preview-hero" onclick="chOpenLb('${heroRid}')">
                <img src="${esc(cur.src)}" alt="${esc(cur.label)}" />
                <div class="cap">
                  <span>${esc(cur.label)}</span>
                  <span>${cur.w ? `${cur.w}×${cur.h}` : ""} · 点击放大</span>
                </div>
              </div>
              ${previews.length > 1 ? `
                <div class="thumb-strip">
                  ${previews.map((p, idx) => `
                    <div class="thumb-mini ${idx === hi ? "active" : ""}" onclick="chSetHero('${esc(t.id)}', ${idx})" title="${esc(p.label)}">
                      <img loading="lazy" src="${esc(p.src)}" />
                    </div>
                  `).join("")}
                </div>
              ` : ""}
            ` : '<div class="preview-hero"><div style="color:var(--muted);">该模块以纯逻辑 SWF 为主，无独立面板预览</div></div>'}
          </div>
          <div>
            <div style="font-weight:700;color:var(--gold);margin-bottom:6px;font-size:13px;">📜 官方关卡结构与机制拆解（AS3 反编译实测）</div>
            <ul class="stage-list">
              ${(t.stages || []).map(st => `<li>${esc(st)}</li>`).join("")}
            </ul>
            <div class="mech-box">💡 <b>单机化与接入评估：</b>${esc(t.mechanics)}</div>
            <div class="swf-pills">
              ${(t.swfs || []).map(sw => `<span class="swf-pill">${esc(sw)}</span>`).join("")}
            </div>
            ${linkedForms.length ? `
              <div style="margin-top:12px;display:flex;align-items:center;justify-content:space-between;gap:8px;background:#101829;border:1px solid #283b60;border-radius:8px;padding:8px 11px;">
                <span style="font-size:12.5px;color:#cde0ff;">♟️ 已提取 <b>${linkedForms.length}</b> 套官方 9 宫格阵型（可直接可视化预览与复制 JSON）</span>
                <button class="small active" onclick="jumpToFormations('${esc(linkedForms[0].sourceGroup)}')">查看敌阵 →</button>
              </div>
            ` : ""}
          </div>
        </div>
      </div>
    `;
  }

  // ==================== VIEWS ====================
  function renderFiveKings() {
    return `
      <div class="toolbar">
        <span style="font-weight:700;color:var(--gold);">👑 初代五王经典挑战全家桶</span>
        <span style="font-size:12.5px;color:var(--muted);">已拉齐诺亚/修尔/帝释天/阿瑞斯/龙炎的获得、进化、超进化与合集共 44+25 个官方 Flash SWF，并直接从 AS3 提取出「修尔的考验 7 阵」与「诺亚超进化 4 阵」完整敌阵。</span>
      </div>
      <div class="topic-list">${DATA.fiveKings.map(renderTopicCard).join("")}</div>
    `;
  }

  function renderKingRoad() {
    const guarders = DATA.kingRoad.guarders.filter(g => g.page === state.krPage);
    const swfs = DATA.kingRoad.swfs.filter(x => x.src);
    return `
      <div class="toolbar">
        <span style="font-weight:700;color:var(--gold);">🗺️ 王者之路 · 官方 3 页 21 关全量解析</span>
        <button class="${state.krPage === 1 ? "active" : ""}" onclick="setKrPage(1)">第 1 页 · 经典7关 (撒古特~暗影所罗)</button>
        <button class="${state.krPage === 2 ? "active" : ""}" onclick="setKrPage(2)">第 2 页 · 7关 (末关圣光宝剑BOSS)</button>
        <button class="${state.krPage === 3 ? "active" : ""}" onclick="setKrPage(3)">第 3 页 · 7关 (末关圣翼飞龙BOSS)</button>
        <label style="font-size:12.5px;color:var(--muted);display:flex;align-items:center;gap:5px;margin-left:auto;cursor:pointer;">
          <input type="checkbox" ${state.krShowRec ? "checked" : ""} onchange="toggleKrRec(this.checked)" /> 展开官方推荐破阵阵容 (RECOMMEND_FORMATION)
        </label>
      </div>
      <div style="margin-bottom:14px;padding:10px 14px;background:rgba(96,165,250,0.1);border:1px solid rgba(96,165,250,0.3);border-radius:9px;font-size:12.5px;color:#cfe3ff;">
        📌 <b>官方源码实证（KingRoadNewConf.as）：</b>
        王者之路 14 个 UI/动画 SWF 与第 1 页 7 枚 Boss 蛋已 100% 就位。客户端内置全部 21 关守关者、破阵策略提示（点名具体护卫如 <b>火箭鸡 / 电刺小子 / 十六 / 武月天</b>）、精魄保底换蛋价、以及 21 套官方推荐过关阵；其中第 14 关（圣光宝剑）与第 21 关（圣翼飞龙）使用 <code>ChallengeBossPanel</code>（经典 BOSS克星关），其余 19 关为纯 5v5 破阵。
      </div>
      <div class="kr-grid">
        ${guarders.map(g => {
          const stBadge = g.petStatus === "active"
            ? '<span class="badge b-green">现役已入包</span>'
            : g.petStatus === "raw"
              ? '<span class="badge b-amber">冷库已拉待打包</span>'
              : '<span class="badge b-gray">未拉动作</span>';
          return `
            <div class="kr-card ${g.isBossStage ? "boss-stage" : ""}">
              <div class="kr-top">
                ${g.avatar ? `<img class="pet-av" src="${esc(g.avatar)}" />` : ""}
                <div style="flex:1;min-width:0;">
                  <div style="font-weight:700;font-size:14.5px;">第 ${g.id} 关 · ${esc(g.name)} <span style="color:var(--muted);font-weight:400;">#${g.petId}</span></div>
                  <div style="font-size:12px;color:var(--muted);">场景：${esc(g.place)} (<code>${esc(g.sceneKey)}</code>) · 推荐战力：${(g.powers || []).join(" / ")}</div>
                </div>
                ${g.eggImg ? `<img class="egg-img" src="${esc(g.eggImg)}" title="官方守关者蛋 egg_${g.eggId}" />` : ""}
              </div>
              <div style="display:flex;gap:6px;flex-wrap:wrap;">
                ${stBadge}
                <span class="badge ${g.isBossStage ? "b-red" : "b-blue"}">${esc(g.stageType)}</span>
                ${g.eggId > 0 ? `<span class="badge b-gold">蛋 #${g.eggId} · 保底 ${g.eggCost} 精魄</span>` : '<span class="badge b-purple">页尾BOSS关</span>'}
              </div>
              ${g.formationDesc ? `<div style="font-size:12.5px;color:#dbe8ff;background:#101829;padding:8px 10px;border-radius:7px;border:1px solid #233353;"><b>官方破阵提示：</b>${esc(g.formationDesc)}</div>` : ""}
              ${state.krShowRec && g.recommendFormation ? `
                <div>
                  <div style="font-size:11.5px;color:var(--gold);margin-bottom:5px;">官方推荐玩家过关阵 · ${esc(g.recommendFormation.formationName)}</div>
                  ${renderGrid3x3(g.recommendFormation.slots)}
                </div>
              ` : ""}
            </div>
          `;
        }).join("")}
      </div>
      <h3 style="margin:22px 0 10px;color:var(--gold);font-size:15px;">🎨 王者之路官方 Flash 面板与过场 SWF 预览 (${swfs.length} 张)</h3>
      <div class="card-grid compact">
        ${swfs.map(renderSwfCard).join("")}
      </div>
    `;
  }

  function renderClassicPets() {
    return `
      <div class="toolbar">
        <span style="font-weight:700;color:var(--gold);">🐉 经典精灵挑战、四圣兽、梦之队与爬塔</span>
        <span style="font-size:12.5px;color:var(--muted);">精选神属前最具代表性的 8 组经典玩法（含时空圣龙 7 套完整官方敌阵、黄金圣龙/碎空经典大BOSS、梦之队 6 宠趣味小游戏、星格/洛萨机制关、经典爬塔群与官方通用单BOSS底层）。</span>
      </div>
      <div class="topic-list">${DATA.classicPets.map(renderTopicCard).join("")}</div>
    `;
  }

  function renderMinigames() {
    const tiers = [
      ["all", `全部经典小游戏 (${DATA.minigames.length})`],
      ["map_classic", `🗺️ 经典地图 GameKing (${DATA.minigames.filter(m => m.tier === "map_classic").length})`],
      ["embedded", `🧩 精灵挑战内嵌小游戏 (${DATA.minigames.filter(m => m.tier === "embedded").length})`],
      ["daily_arcade", `🎡 游乐中心与日常休闲 (${DATA.minigames.filter(m => m.tier === "daily_arcade").length})`],
    ];
    const list = DATA.minigames.filter(m => state.mgTier === "all" || m.tier === state.mgTier);
    return `
      <div class="toolbar">
        ${tiers.map(([k, lbl]) => `<button class="${state.mgTier === k ? "active" : ""}" onclick="setMgTier('${k}')">${lbl}</button>`).join("")}
        <span class="spacer"></span>
        <span class="stat-txt">已拉齐 <b>game/*</b> 全部 11 款经典地图小游戏原包！</span>
      </div>
      <div class="card-grid">
        ${list.map(m => {
          const rid = reg({
            key: "mg:" + m.id,
            title: `${m.title} (${m.genre})`,
            relPath: m.swf,
            layer: "经典小游戏",
            dim: m.scene,
            src: m.thumb,
            thumb: m.thumb,
            tag: "🚀 下一步开发",
            note: m.desc,
          });
          const pCls = m.priority.includes("首选") || m.priority.includes("首跑") || m.priority.includes("低垂") ? "b-green" : (m.priority.includes("推荐") || m.priority.includes("标杆") ? "b-gold" : "b-gray");
          return `
            <div class="asset-card">
              <div class="thumb-box" onclick="chOpenLb('${rid}')">
                <span class="badge ${pCls} thumb-badge">${esc(m.priority)}</span>
                ${m.thumb ? `<img loading="lazy" src="${esc(m.thumb)}" alt="${esc(m.title)}" />` : '<div style="color:var(--muted);font-size:12px;">矢量/代码驱动小游戏</div>'}
                <span class="thumb-dim">${esc(m.genre)}</span>
              </div>
              <div class="card-body">
                <div class="card-title">${esc(m.title)}</div>
                <div style="font-size:11.5px;color:var(--gold);">📍 ${esc(m.scene)} ${m.asCount ? `· AS3 ${m.asCount}类` : ""}</div>
                <div class="card-desc">${esc(m.desc)}</div>
                <div style="font-family:Consolas,monospace;font-size:11px;color:#8ea8d9;">${esc(m.swf)}</div>
                <div class="card-foot">
                  <button class="small" onclick="chCopy('${rid}')">复制路径</button>
                  <button class="small primary" onclick="chAddCart('${rid}')">+ 选定接入</button>
                </div>
              </div>
            </div>
          `;
        }).join("")}
      </div>
    `;
  }

  function renderFormationsAndBosses() {
    const groups = Array.from(new Set(DATA.formations.map(f => f.sourceGroup)));
    const q = state.formQuery.trim().toLowerCase();
    const list = DATA.formations.filter(f => {
      if (state.formGroup !== "all" && f.sourceGroup !== state.formGroup) return false;
      if (q) {
        const hay = [f.title, f.sourceGroup, f.formationName, ...(f.slots || []).map(x => x.name + x.petId)].join(" ").toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });

    return `
      <div class="toolbar">
        <select onchange="setFormGroup(this.value)">
          <option value="all">全部官方阵容来源 (${DATA.formations.length} 套)</option>
          ${groups.map(g => `<option value="${esc(g)}" ${state.formGroup === g ? "selected" : ""}>${esc(g)}</option>`).join("")}
        </select>
        <input type="text" placeholder="搜精灵名 / 阵型 / 挑战名（如：诺亚 / 梦梦 / 修尔）..." value="${esc(state.formQuery)}" oninput="setFormQuery(this.value)" />
        <span class="spacer"></span>
        <span class="stat-txt">
          圆点图例：<b style="color:var(--green);">● 现役入包</b> · <b style="color:var(--amber);">● 冷库已有动作</b> · <b style="color:#6d80a6;">● 待拉动作</b> · 匹配 <b>${list.length}</b> 套
        </span>
      </div>

      <div class="form-grid-cards">
        ${list.map(renderFormationCard).join("") || '<div style="color:var(--muted);padding:20px;">无匹配阵容</div>'}
      </div>

      <h3 style="margin:26px 0 10px;color:var(--gold);font-size:15.5px;">👹 经典大BOSS形态 (faceId 70xxx) 与「BOSS克星」单机化对照</h3>
      <div style="margin-bottom:12px;padding:11px 14px;background:rgba(248,113,113,0.09);border:1px solid rgba(248,113,113,0.3);border-radius:9px;font-size:13px;color:#ffd6d6;">
        <b>关于“以前 BOSS 最后一关都是 BOSS 克星打大 BOSS 形态”的调研结论：</b><br/>
        官方 CDN 至今仍保留初代五王、黄金圣龙、碎空终结者的 <b>独立巨型 BOSS 战斗动作 (<code>70xxx</code>) 与专属超杀特效</b>，且官方 AS3 明确分成了 <code>NormalFightPanel (5v5破阵)</code> 与 <code>BossPanel / fightonebosscommon (大血条累计伤害)</code> 两套模板。<br/>
        <b>单机版推荐采取「底盘双模式支持，默认去氪去强制克星门槛」：</b>
        ① <b>经典原味大BOSS模式</b>（保留 70xxx 巨型帅气外观 + 单体高血条 + BOSS克星有额外增伤但不强制锁死，普通满级队也能靠属性克制与策略打过）；
        ② <b>纯粹 5v5 破阵模式</b>（如修尔的考验 7 阵、王者之路第 1 页、时空圣龙前 3 关，完全无需额外练 BOSS 克星队）。
      </div>

      <table class="data-tbl">
        <thead><tr><th>精灵</th><th>大BOSS外观 (faceId)</th><th>体积</th><th>专属普攻 / 超杀特效</th><th>原版末关规则</th><th>核对备注</th></tr></thead>
        <tbody>
          ${DATA.bossForms.map(b => `
            <tr>
              <td>
                <div style="display:flex;align-items:center;gap:8px;">
                  ${b.pet.avatar ? `<img src="${esc(b.pet.avatar)}" style="width:32px;height:32px;object-fit:contain;border-radius:5px;" />` : ""}
                  <b>${esc(b.pet.name)}</b> <span style="color:var(--muted);">#${b.pet.id}</span>
                </div>
              </td>
              <td><span class="badge b-gold">action${b.bossFaceId}.swf</span></td>
              <td>${esc(b.bytes)}</td>
              <td><code class="path">${esc(b.skills)}</code></td>
              <td>${esc(b.classicFinal)}</td>
              <td style="color:var(--muted);">${esc(b.note)}</td>
            </tr>
          `).join("")}
        </tbody>
      </table>

      <h3 style="margin:22px 0 10px;color:var(--gold);font-size:15.5px;">⚙️ 官方通用单BOSS配置表实录 (fightonebosscommon.swf 内嵌 XML)</h3>
      <table class="data-tbl">
        <thead><tr><th>BOSS 标识</th><th>目标精灵</th><th>最大血量 (maxHp)</th><th>轮次 × 每轮次数</th><th>原属场景</th><th>伤害阶梯里程碑</th></tr></thead>
        <tbody>
          ${DATA.singleBosses.map(sb => `
            <tr>
              <td><b>${esc(sb.desc)}</b><br/><code class="path">${esc(sb.key)}</code></td>
              <td>
                <div style="display:flex;align-items:center;gap:7px;">
                  ${sb.avatar ? `<img src="${esc(sb.avatar)}" style="width:28px;height:28px;object-fit:contain;" />` : ""}
                  <span>${esc(sb.petName || ("#" + sb.raceId))} (#${sb.raceId})</span>
                </div>
              </td>
              <td><b style="color:var(--red);">${sb.maxHp ? (sb.maxHp / 10000).toLocaleString() + " 万" : "—"}</b></td>
              <td>${sb.outterRound} 轮 × ${sb.innerFightRound || 1} 次</td>
              <td><code class="path">${esc(sb.outterScene)}${sb.innerScene ? " → " + esc(sb.innerScene) : ""}</code></td>
              <td style="font-size:11.5px;color:var(--muted);max-width:340px;word-break:break-all;">${esc(sb.milestones || "累计击破直领")}</td>
            </tr>
          `).join("")}
        </tbody>
      </table>
    `;
  }

  function renderArchitecture() {
    return `
      <div class="arch-grid">
        <div class="arch-box">
          <h3>🎨 表现层：每只精灵 1:1 定制官方独立面板</h3>
          <ul>
            <li><b>尊重经典差异化体验：</b>不强行套同一张丑陋的通用列表皮！每个精灵挑战均通过 <code>aoqi-flash-ui-panel</code> 规范导出官方原装 Flash 面板（背景 + 关卡按钮 + 动效 + 三层减法 Prefab）。</li>
            <li><b>两种面板构建成本分层：</b>
              <br/>· <b>数据驱动布局型</b>（80% 经典挑战，如修尔的考验、黄金圣龙、白虎、四圣兽）：复用升级版 <code>PetChallengePanelController</code> + <code>layout.json</code> 坐标驱动，只换图与坐标，几乎零新 UI 代码。
              <br/>· <b>旗舰定制 Presenter 型</b>（20% 复杂玩法，如王者之路 3 页地图、诺亚超进化 5 试炼、帝释天 4 子面板、小炎 4 炼）：薄薄一层专属 View 脚本，全部状态读写仍委托底层通用服务！
            </li>
          </ul>
        </div>
        <div class="arch-box">
          <h3>⚙️ 底层逻辑：一套通用数据驱动挑战底座</h3>
          <ul>
            <li><b>统一数据契约 (<code>Aoqi.Data</code>)：</b><code>ChallengeTopicDef</code> 包含有序/DAG 节点 <code>ChallengeNodeDef[]</code>，支持 5 种标准节点类型：
              <code>FormationBreak</code>（5v5破阵）、<code>GiantBoss</code>（单体大BOSS累计伤害）、<code>Minigame</code>（内嵌小游戏）、<code>CollectGate</code>（材料/能量门槛）、<code>EvolutionClaim</code>（进化/领蛋领宠）。
            </li>
            <li><b>统一进度与存档 (<code>ChallengeProgressService</code>)：</b>纯 C# 零 Unity 依赖（可跑 Mono 单测），记录节点通关、大BOSS本轮剩余血量、祝福增伤等级、收集进度与首通标记。</li>
            <li><b>统一战斗桥 (<code>ChallengeBattleBridge</code>)：</b>将 <code>FormationBreak</code> 与 <code>GiantBoss</code> 均转为 <code>BattleTransitionRequest</code> 进 <code>BattleSandbox.unity</code>，战后回传胜负、存活数、回合数、对 BOSS 伤害。</li>
            <li><b>统一小游戏回调 (<code>IMinigameRunner</code>)：</b>任何独立或内嵌小游戏结束后统一返回 <code>MinigameResult(cleared, score, rewards)</code>，直接推进关卡或发放金币/经验果！</li>
          </ul>
        </div>
        <div class="arch-box">
          <h3>🚀 首批 3 个“最小闭环”试跑标杆建议</h3>
          <ul>
            <li><b>标杆 ① · 王者之路第 1 页（纯 5v5 破阵 + 掉蛋保底兑换）</b>：UI SWF 与 7 颗蛋全齐，优先打磨「战前敌阵预览 → 快捷调阵 → 破阵 → 精魄换蛋」闭环。</li>
            <li><b>标杆 ② · 修尔的考验（7 套 100% 官方硬编码敌阵 + 独立官方面板）</b>：无需脑补敌阵，直接验证「数据驱动独立面板 + 多阵型破阵 + 获宠」。</li>
            <li><b>标杆 ③ · 轻量小游戏闭环（风铃路口「果宝爱吃豆」或「阿瑞接果子 / 精灵连连看」）</b>：把 <code>IMinigameRunner</code> 接口跑通，验证大世界/挑战面板唤起小游戏并回写存档奖励！</li>
            <li><b>进阶验证 ④ · 黄金圣龙 / 诺亚超进化（大BOSS形态 70xxx）</b>：测试「大BOSS累计伤害进度条 + BOSS克星可选增伤（不锁死平民队）」机制。</li>
          </ul>
        </div>
      </div>

      <div class="arch-box">
        <h3>📐 推荐统一数据契约草案 (<code>Assets/_Project/Configs/challenges/*.json</code>)</h3>
        <pre class="code-block">{
  "challengeId": "five_nuoya_super",
  "category": "five_kings",             // five_kings | king_road | classic_pet | tower | minigame
  "presentationMode": "custom_presenter", // layout_driven | custom_presenter
  "panelLayoutId": "challenge_nuoya",
  "reward": { "type": "pet_or_evolve", "petId": 496, "eggId": 0 },
  "blessings": [
    { "id": "five_king_bond", "desc": "背包拥有其他五王每只 +15% 伤害", "maxStacks": 4 }
  ],
  "nodes": [
    {
      "nodeId": "jifa_1",
      "title": "激发之试 · 第1阵 (小五王)",
      "nodeType": "FormationBreak",      // FormationBreak | GiantBoss | Minigame | CollectGate
      "requires": [],
      "enemyFormation": {
        "formationId": 1,
        "slots": [
          { "slot": 2, "petId": 856, "lv": 80 },
          { "slot": 4, "petId": 511, "lv": 80 },
          { "slot": 5, "petId": 713, "lv": 80 },
          { "slot": 6, "petId": 738, "lv": 80 },
          { "slot": 8, "petId": 495, "lv": 80 }
        ]
      },
      "rules": ["no_change_team_optional"],
      "firstClearRewards": [{ "type": "gold", "amount": 5000 }]
    },
    {
      "nodeId": "tupo_boss",
      "title": "突破之试 · 传奇诺亚大BOSS",
      "nodeType": "GiantBoss",
      "requires": ["jifa_1"],
      "bossConfig": {
        "unitId": 496, "bossFaceId": 70496,
        "maxHp": 350000, "attemptsPerRound": 5,
        "bossBusterBonusPct": 50,        // BOSS克星有加成，但平民队也能打
        "allowModern5v5Alt": true        // 单机可选切换为5v5破阵版
      }
    }
  ]
}</pre>
      </div>
    `;
  }

  function renderSwfCard(item) {
    const rid = reg({
      key: item.relPath,
      title: item.shortPath,
      relPath: item.relPath,
      layer: item.groupLabel,
      dim: item.w ? `${item.w}×${item.h} · ${item.kb}KB` : `${item.kb}KB`,
      src: item.src,
      thumb: item.src,
      tag: "🎨 UI选型",
    });
    return `
      <div class="asset-card">
        <div class="thumb-box" onclick="chOpenLb('${rid}')">
          <span class="badge ${item.src ? "b-green" : "b-gray"} thumb-badge">${esc(item.group)}</span>
          ${item.src ? `<img loading="lazy" src="${esc(item.src)}" alt="${esc(item.shortPath)}" />` : `<div style="color:var(--muted);font-size:11.5px;text-align:center;padding:8px;">纯逻辑/代码 SWF<br/>${item.asCount ? `(${item.asCount} 个 AS3 类)` : ""}</div>`}
          <span class="thumb-dim">${item.w ? `${item.w}×${item.h}` : `${item.kb}KB`}</span>
        </div>
        <div class="card-body">
          <div class="card-title" style="font-size:12px;word-break:break-all;" title="${esc(item.shortPath)}">${esc(item.shortPath)}</div>
          ${item.cnSample ? `<div style="font-size:11px;color:var(--muted);overflow:hidden;text-overflow:ellipsis;white-space:nowrap;" title="${esc(item.cnSample)}">${esc(item.cnSample)}</div>` : ""}
          <div class="card-foot">
            <button class="small" onclick="chCopy('${rid}')">复制路径</button>
            <button class="small" onclick="chAddCart('${rid}')">+ 选品</button>
          </div>
        </div>
      </div>
    `;
  }

  function renderRawSwfs() {
    const q = state.swfQuery.trim().toLowerCase();
    const groups = [
      ["all", `全部 (${DATA.rawSwfs.length})`],
      ["five_kings", `👑 五王 (${DATA.rawSwfs.filter(x => x.group === "five_kings").length})`],
      ["kingroad", `🗺️ 王者之路 (${DATA.rawSwfs.filter(x => x.group === "kingroad").length})`],
      ["classic_pets", `🐉 经典精灵与爬塔 (${DATA.rawSwfs.filter(x => x.group === "classic_pets").length})`],
      ["boss_system", `👹 BOSS公共底层 (${DATA.rawSwfs.filter(x => x.group === "boss_system").length})`],
      ["minigames", `🎮 经典小游戏 (${DATA.rawSwfs.filter(x => x.group === "minigames").length})`],
    ];
    const list = DATA.rawSwfs.filter(x => {
      if (state.swfGroup !== "all" && x.group !== state.swfGroup) return false;
      if (state.swfOnlyVisual && !x.src) return false;
      if (q && !(x.shortPath.toLowerCase().includes(q) || (x.cnSample || "").toLowerCase().includes(q))) return false;
      return true;
    });
    return `
      <div class="toolbar">
        ${groups.map(([k, lbl]) => `<button class="${state.swfGroup === k ? "active" : ""}" onclick="setSwfGroup('${k}')">${lbl}</button>`).join("")}
        <label style="font-size:12px;color:var(--muted);display:flex;align-items:center;gap:4px;cursor:pointer;">
          <input type="checkbox" ${state.swfOnlyVisual ? "checked" : ""} onchange="setSwfVis(this.checked)" /> 仅显示有可视化面板图
        </label>
        <input type="text" placeholder="搜文件名或中文词条..." value="${esc(state.swfQuery)}" oninput="setSwfQuery(this.value)" />
        <span class="spacer"></span>
        <span class="stat-txt">显示 <b>${list.length}</b> / ${DATA.rawSwfs.length}</span>
      </div>
      <div class="card-grid compact">
        ${list.map(renderSwfCard).join("") || '<div style="color:var(--muted);padding:20px;">无匹配 SWF</div>'}
      </div>
    `;
  }

  // Global handlers
  window.setSub = sub => { state.sub = sub; render(); window.scrollTo({ top: 0, behavior: "instant" }); };
  window.setKrPage = p => { state.krPage = p; render(); };
  window.toggleKrRec = v => { state.krShowRec = v; render(); };
  window.setMgTier = t => { state.mgTier = t; render(); };
  window.setFormGroup = g => { state.formGroup = g; render(); };
  window.setFormQuery = q => { state.formQuery = q; render(); };
  window.setSwfGroup = g => { state.swfGroup = g; render(); };
  window.setSwfVis = v => { state.swfOnlyVisual = v; render(); };
  window.setSwfQuery = q => { state.swfQuery = q; render(); };
  window.jumpToFormations = grp => {
    state.sub = "formations";
    state.formGroup = grp || "all";
    state.formQuery = "";
    render();
    window.scrollTo({ top: 0, behavior: "smooth" });
  };

  function render() {
    REG.clear();
    regSeq = 0;

    const kpis = `
      <div class="kpi-strip">
        <div class="kpi"><div class="k-label">📦 已拉官方挑战 SWF</div><div class="k-val">${s.totalSwfs}</div><div class="k-sub">已烘焙 ${s.bakedPreviews} 张面板/游戏预览</div></div>
        <div class="kpi"><div class="k-label">👑 五王 & 经典精灵专题</div><div class="k-val">${s.fiveKingTopics + s.classicPetTopics}</div><div class="k-sub">五王 ${s.fiveKingTopics} 组 + 经典宠/塔 ${s.classicPetTopics} 组</div></div>
        <div class="kpi"><div class="k-label">🗺️ 王者之路全量解析</div><div class="k-val">${s.kingRoadGuarders} 关</div><div class="k-sub">3 页 × 7 关 + 21 套官方推荐阵</div></div>
        <div class="kpi"><div class="k-label">♟️ 已提取官方 9 宫格敌阵</div><div class="k-val">${s.officialFormations} 套</div><div class="k-sub">AS3/XML 原生精确站位 · 零猜阵</div></div>
        <div class="kpi"><div class="k-label">🎮 经典小游戏库存</div><div class="k-val">${s.minigamesCount} 款</div><div class="k-sub">含全部 11 款地图 GameKing 原包</div></div>
      </div>
    `;

    const subNav = `
      <div class="subtabs">
        <button class="${state.sub === "five_kings" ? "active" : ""}" onclick="setSub('five_kings')">👑 五王挑战 (${s.fiveKingTopics})</button>
        <button class="${state.sub === "kingroad" ? "active" : ""}" onclick="setSub('kingroad')">🗺️ 王者之路 (${s.kingRoadGuarders}关)</button>
        <button class="${state.sub === "classic_pets" ? "active" : ""}" onclick="setSub('classic_pets')">🐉 经典精灵与爬塔 (${s.classicPetTopics})</button>
        <button class="${state.sub === "minigames" ? "active" : ""}" onclick="setSub('minigames')">🎮 经典小游戏 (${s.minigamesCount})</button>
        <button class="${state.sub === "formations" ? "active" : ""}" onclick="setSub('formations')">♟️ 官方敌阵 & 大BOSS库 (${s.officialFormations})</button>
        <button class="${state.sub === "arch" ? "active" : ""}" onclick="setSub('arch')">🧩 底层通用架构 & 试跑方案</button>
        <button class="${state.sub === "raw_swfs" ? "active" : ""}" onclick="setSub('raw_swfs')">📦 全量原始 SWF (${s.totalSwfs})</button>
      </div>
    `;

    let body = "";
    if (state.sub === "five_kings") body = renderFiveKings();
    else if (state.sub === "kingroad") body = renderKingRoad();
    else if (state.sub === "classic_pets") body = renderClassicPets();
    else if (state.sub === "minigames") body = renderMinigames();
    else if (state.sub === "formations") body = renderFormationsAndBosses();
    else if (state.sub === "arch") body = renderArchitecture();
    else if (state.sub === "raw_swfs") body = renderRawSwfs();

    document.getElementById("appMain").innerHTML = kpis + subNav + body;
    syncCartCount();
  }

  render();
})();
