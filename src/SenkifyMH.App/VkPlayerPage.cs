namespace SenkifyMH.App;

internal static class VkPlayerPage
{
    internal const string Read = """
        (() => {
          const one = (selector, root = document) => root.querySelector(selector);
          const text = node => node?.textContent?.trim() || "";
          const byId = id => one('[data-testid="' + id + '"]');
          const seconds = value => /^\d{1,3}(:\d{2}){1,2}$/.test(value)
            ? value.split(":").reduce((n, part) => n * 60 + Number(part), 0) : 0;
          const state = window.__senkifyVkTrackLengths ??= new Map();
          const block = byId("AudioPage_PlayerBlock");
          const toggle = byId("audio-player-controls-state-button");
          const current = one(".audio_row__current");
          const item = navigator.mediaSession?.metadata;
          const title = item?.title || text(byId("audioplayeraudioinfo-title")) || text(current && one(".audio_row__title_inner", current));
          const artist = item?.artist || text(byId("AudioPlayerBlock_Authors")) || text(current && one(".audio_row__performers", current));
          const key = value => value.trim().replace(/\s+/g, " ").toLowerCase();
          for (const row of document.querySelectorAll('[data-testid="MusicTrackRow"]')) {
            if (one('[aria-label*="риостановить"],[aria-label*="ause"]', row)) continue;
            const name = key(text(one('[data-testid="MusicTrackRow_Title"]', row)));
            const durationNode = one('[data-testid="MusicTrackRow_Duration"]', row);
            const length = seconds(text(durationNode));
            if (name && length > 0 && !state.has(name) && state.size < 1000 && name !== key(title)) state.set(name, length);
          }
          for (const row of document.querySelectorAll(".audio_row_playable:not(.audio_row__current)")) {
            const name = key(text(one(".audio_row__title_inner", row)));
            const length = seconds(text(one(".audio_row__duration", row)));
            if (name && length > 0 && !state.has(name) && state.size < 1000) state.set(name, length);
          }
          if (!title || !(toggle || current)) return null;
          const widgetTimer = current && one(".audio_row__duration", current);
          const timer = text(byId("AudioPlayerBlock_ProgressTimer") || widgetTimer);
          const fraction = block && [...block.querySelectorAll('[data-testid="AudioPlayerBlock_ProgressBar"] [role=slider]')][1];
          const ratio = Number(fraction?.getAttribute("aria-valuenow")) / 100;
          let duration = state.get(key(title)) || 0;
          if (!duration && ratio >= .025 && ratio <= 1) {
            const remaining = /^[-−]/.test(timer);
            const estimate = seconds(timer.replace(/^[-−]/, "")) / (remaining ? Math.max(.001, 1 - ratio) : ratio);
            if (estimate >= 5 && estimate <= 360000) duration = Math.round(estimate);
          }
          if (current && !block && !duration) {
            const length = seconds(text(widgetTimer));
            if (length > 20 && !state.has(key(title))) state.set(key(title), length);
            duration = state.get(key(title)) || 0;
          }
          let position = seconds(timer.replace(/^[-−]/, ""));
          if (/^[-−]/.test(timer) && duration > 0) position = duration - position;
          if (current && !block && position === duration) position = 0;
          const toggleLabel = text(toggle).toLowerCase();
          const playing = toggle ? /пауза|pause/.test(toggleLabel) : !!current?.classList.contains("audio_row__playing");
          return { title, artist, duration, position, playing, canSeek: !!fraction, cover: item?.artwork?.[0]?.src || "" };
        })()
        """;

    internal const string Controls = """
        command => {
          const select = id => document.querySelector('[data-testid="' + id + '"]');
          const widget = document.querySelector(".audio_row__current");
          const ids = { toggle: "state", previous: "backward", next: "forward", pause: "state" };
          let button = select("audio-player-controls-" + ids[command] + "-button");
          if (command === "pause" && button && !/пауза|pause/i.test(button.textContent)) return false;
          if (!button && widget) {
            if (command === "pause" && !widget.classList.contains("audio_row__playing")) return false;
            if (command === "toggle" || command === "pause") button = widget;
            else {
              const rows = [...document.querySelectorAll(".audio_row_playable")];
              button = rows[rows.indexOf(widget) + (command === "next" ? 1 : -1)];
            }
          }
          if (!button || button.disabled) return false;
          button.click();
          return true;
        }
        """;

    internal const string SeekTarget = """
        fraction => {
          const bar = document.querySelector('[data-testid="AudioPlayerBlock_ProgressBar"]');
          if (!bar || !Number.isFinite(fraction)) return null;
          if (bar.getBoundingClientRect().right > window.innerWidth)
            bar.scrollIntoView({ block: "nearest", inline: "center" });
          const box = bar.getBoundingClientRect();
          const x = box.left + box.width * fraction, y = box.top + box.height / 2;
          return box.width > 0 && x > 0 && y > 0 && x < window.innerWidth && y < window.innerHeight ? { x, y } : null;
        }
        """;

    internal const string PlayTarget = """
        (() => {
          const button = document.querySelector('[data-testid=Action_TogglePlaying]');
          if (!button || button.disabled) return null;
          button.scrollIntoView({ block: "center", inline: "center" });
          const box = button.getBoundingClientRect();
          return { x: box.left + box.width / 2, y: box.top + box.height / 2 };
        })()
        """;

    internal const string MeasureQueue = """
        (() => {
          const label = document.querySelector('[data-testid=musicplayliststatistics-title]');
          const count = document.querySelectorAll('[data-testid=MusicTrackRow]').length;
          const total = [...(label?.parentElement?.children || [])]
            .map(node => node.textContent.trim()).find(value => /^\d{1,5}$/.test(value));
          return { count, total: Number(total) || 0, start: scrollY };
        })()
        """;

    internal const string ExpandTarget = """
        (() => {
          const button = document.querySelector('[data-testid=audiolistitems-expandbutton]');
          if (!button) return null;
          button.scrollIntoView({ block: "center", inline: "center" });
          const box = button.getBoundingClientRect();
          return { x: Math.min(window.innerWidth - 12, box.left + box.width / 2), y: box.top + box.height / 2 };
        })()
        """;

    internal const string LoadNext = """
        (() => {
          window.scrollTo(0, document.scrollingElement?.scrollHeight || document.body.scrollHeight);
          return document.querySelectorAll('[data-testid="MusicTrackRow"]').length;
        })()
        """;

    internal const string PlaylistTitle = """
        (() => {
          const ending = /\s+слушать онлайн бесплатно.*$|\s*[-—|]\s*VK(?:ontakte)?(\s.*)?$/i;
          const title = document.title.trim();
          return title && !/^(вконтакте|vk|playlist widget)$/i.test(title) ? title.replace(ending, "").trim() : "";
        })()
        """;
}
