// The web form of the report relay (issue #834). It asks the relay for a
// proof-of-work challenge (ALTCHA format), finds the hidden number with the
// browser's own SHA-256, and sends the form with the answer. Nothing is
// loaded from any other site.
"use strict";

(function () {
  const form = document.getElementById("report");
  const status = document.getElementById("status");
  const button = form.querySelector("button[type=submit]");

  const messages = {
    "rate-limited": "Too many reports from here. Try again in an hour.",
    "daily-cap": "Too many reports today. Try again tomorrow, or sign in to report it.",
    "busy": "Many reports are being sent right now. Try again in a minute.",
    "proof": "The check before sending failed. Try again.",
    "too-large": "The report is too large. Try again without the file, or with a smaller one.",
    "attachment-type": "The file must be the game's log (text) or a saved city (.ossave).",
    "invalid": "Check the title (5 to 120 characters) and the description (at least 10).",
  };
  const unreachable = "The report could not be delivered. Try again later, or sign in to report it.";

  function say(text, isError) {
    status.textContent = text;
    status.className = isError ? "error" : "";
  }

  function hex(buffer) {
    return Array.from(new Uint8Array(buffer), b => b.toString(16).padStart(2, "0")).join("");
  }

  async function solve(challenge) {
    const encoder = new TextEncoder();
    for (let n = 0; n <= challenge.maxnumber; n++) {
      const digest = await crypto.subtle.digest("SHA-256", encoder.encode(challenge.salt + n));
      if (hex(digest) === challenge.challenge) {
        return n;
      }
    }
    return -1;
  }

  form.addEventListener("submit", async event => {
    event.preventDefault();
    const title = form.elements["title"].value.trim();
    const description = form.elements["description"].value.trim();
    if (title.length < 5 || title.length > 120 || description.length < 10) {
      say(messages.invalid, true);
      return;
    }
    if (!window.crypto || !crypto.subtle) {
      say("This browser cannot do the check before sending. Try another browser.", true);
      return;
    }

    button.disabled = true;
    say("Sending…", false);
    try {
      const reply = await fetch("api/challenge", { cache: "no-store" });
      if (!reply.ok) {
        throw new Error("challenge");
      }
      const challenge = await reply.json();
      const number = await solve(challenge);
      if (number < 0) {
        throw new Error("solve");
      }

      const data = new FormData(form);
      if (!form.elements["attachment"].files.length) {
        data.delete("attachment");
      }
      data.set("altcha", btoa(JSON.stringify({
        algorithm: challenge.algorithm,
        challenge: challenge.challenge,
        number: number,
        salt: challenge.salt,
        signature: challenge.signature,
      })));

      const sent = await fetch("api/report", { method: "POST", body: data });
      let answer = null;
      try {
        answer = await sent.json();
      } catch (e) {
        answer = null;
      }
      if (sent.ok && answer && answer.ok) {
        form.reset();
        say("Thank you: your report is in.", false);
      } else {
        say((answer && messages[answer.error]) || unreachable, true);
      }
    } catch (e) {
      say(unreachable, true);
    } finally {
      button.disabled = false;
    }
  });
})();
