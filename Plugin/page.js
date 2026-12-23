// The plugin's page in Sanctum. The mod keeps what it sent in this plugin's storage:
//   sent              { [pawn]: { card, name, colony, at } }
//   marks:<pawn>      a hash of each part of the card as it was last sent
// Names come from the game and its mods, so they only ever go in as text (h and fill do that).

import { $, h, fill, errorText, statusLine } from '/ext-ui.js';

const { storage } = window.sanctum;
const EVERY = 5000;
const SURE = 4000;

const say = statusLine($('status'));
const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });
let shown;

const isObject = (v) => typeof v === 'object' && v !== null && !Array.isArray(v);
const read = async () => {
	const sent = await storage.get('sent');
	return isObject(sent) ? sent : {};
};

async function unlink(pawn) {
	// Read again: the game may have sent someone since the list was drawn.
	const { [pawn]: gone, ...rest } = await read();
	if (gone) await storage.set('sent', rest);
	await storage.set(`marks:${pawn}`, null);
}

/** Asks once more on the button itself, and forgets the question after a moment. */
function unlinkButton(pawn, name) {
	let sure = false;
	const ask = (on) => {
		sure = on;
		button.textContent = on ? 'Really?' : 'Unlink';
		button.setAttribute('aria-label', on ? `Really unlink ${name}?` : `Unlink ${name}`);
		button.classList.toggle('danger', on);
	};
	const button = h('button', {
		type: 'button',
		class: 'btn',
		onclick: async () => {
			if (!sure) {
				ask(true);
				setTimeout(() => ask(false), SURE);
				return;
			}
			button.disabled = true;
			try {
				await unlink(pawn);
				say(`Unlinked ${name}`);
			} catch (e) {
				say(errorText(e), true);
			}
			button.disabled = false;
			await refresh();
		}
	});
	ask(false);
	return button;
}

function person([pawn, { name, colony, at }]) {
	const when = Number.isFinite(at) ? date.format(at) : '';
	return h(
		'li',
		null,
		h(
			'div',
			{ class: 'who' },
			h('b', null, String(name)),
			h('span', null, [colony, when].filter(Boolean).join(' · '))
		),
		unlinkButton(pawn, String(name))
	);
}

async function refresh() {
	const sent = await read();
	const now = JSON.stringify(sent);
	if (now === shown) return;
	shown = now;
	const people = Object.entries(sent)
		.filter(([, p]) => isObject(p))
		.sort(([, a], [, b]) => b.at - a.at);
	fill($('people'), people.map(person));
	$('count').textContent = people.length || '';
	$('empty').hidden = people.length > 0;
	$('about').hidden = people.length === 0;
}

const look = () =>
	document.visibilityState === 'visible' && refresh().catch((e) => say(errorText(e), true));

// The mod knows Sanctum's usual port. Any other has to go in its settings.
if (/^(localhost|127\.0\.0\.1)$/.test(location.hostname) && location.port !== '3033') {
	const port = location.port || '80';
	fill($('port'), 'In the mod’s settings, set Sanctum’s port to ', h('b', null, port), '.');
	$('port').hidden = false;
}

look();
document.addEventListener('visibilitychange', look);
setInterval(look, EVERY);
