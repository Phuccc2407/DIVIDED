import { verifyMath } from './verify-math.mjs';
import fs from 'node:fs';
import assert from 'node:assert/strict';
const root=new URL('../../Assets/Resources/GlassBridgeQuestions/',import.meta.url);
for(const name of ['History','Literature','Mathematics','Science']) {
 const text=fs.readFileSync(new URL(name+'.asset',root),'utf8');
 const rows=[...text.matchAll(/  - id: (.+)\n    question: (.+)\n    correctAnswer: (.+)\n    wrongAnswer: (.+)/g)]
  .map(m=>({id:m[1],q:JSON.parse(m[2]),c:JSON.parse(m[3]),w:JSON.parse(m[4])}));
 assert.equal(rows.length,200);assert.equal(new Set(rows.map(r=>r.id)).size,200);
 assert.equal(new Set(rows.map(r=>r.q.toLowerCase().trim())).size,200);
 for(const r of rows) {assert(r.q.trim()&&r.c.trim()&&r.w.trim());assert.notEqual(r.c,r.w);assert(!/[\uFFFD\x00-\x08\x0b\x0c\x0e-\x1f]/.test(r.q+r.c+r.w));}
 if(name==='Mathematics') for(const r of rows) verifyMath(r);
 console.log(`PASS ${name}: 200 questions, unique IDs/prompts, valid text/answers.`);
}
