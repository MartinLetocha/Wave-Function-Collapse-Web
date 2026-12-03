const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const context = { window: {} };
vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../WaveFunctionCollapseWeb/wwwroot/map.js'), 'utf8'), context);
const element = { getBoundingClientRect: () => ({ left: 10.25, top: 20.5, width: 300.5, height: 120.25 }) };
const cell = (x, y) => context.window.mapCoordinates.getCell(element, x, y, 6, 3);
assert.equal(cell(10.25, 20.5).x, 0);
assert.equal(cell(10.25, 20.5).y, 0);
assert.equal(cell(161, 81).x, 3);
assert.equal(cell(161, 81).y, 1);
assert.equal(cell(310.74, 140.74).x, 5);
assert.equal(cell(310.74, 140.74).y, 2);
for (const [x, y] of [[10, 30], [20, 20], [310.75, 40], [40, 140.75]]) {
    assert.equal(cell(x, y), null, 'Outside the map must not paint a hidden tile');
}
console.log('PASS fractional, rectangular, and out-of-bounds map coordinates');
