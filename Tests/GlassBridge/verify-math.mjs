import assert from 'node:assert/strict';
export function verifyMath(r){
 let m,expected;
 if(m=r.q.match(/^Tính (\d+) \+ (\d+) x (\d+)/))expected=+m[1]+ +m[2]*+m[3];
 else if(m=r.q.match(/^1\/(\d+) của (\d+)/))expected=+m[2]/+m[1];
 else if(m=r.q.match(/^Tìm x: (\d+)x \+ (\d+) = (\d+)/))expected=(+m[3]-+m[2])/+m[1];
 else if(m=r.q.match(/^(\d+)% của (\d+)/))expected=+m[1]*+m[2]/100;
 else if(m=r.q.match(/^Áo giá (\d+) nghìn, giảm (\d+)%/))expected=+m[1]-+m[1]*+m[2]/100;
 else if(m=r.q.match(/^Hình chữ nhật dài (\d+) cm, rộng (\d+) cm\. Chu vi/))expected=2*(+m[1]+ +m[2]);
 else if(m=r.q.match(/^Hình chữ nhật dài (\d+) cm, rộng (\d+) cm\. Diện tích/))expected=+m[1]*+m[2];
 else if(m=r.q.match(/^Số tiếp theo: (\d+), (\d+), (\d+), (\d+)/)){
  assert.equal(+m[2]-+m[1],+m[3]-+m[2]);assert.equal(+m[3]-+m[2],+m[4]-+m[3]);expected=2*+m[4]-+m[3];
 }
 else if(m=r.q.match(/^Trung bình cộng của (\d+), (\d+), (\d+)/))expected=(+m[1]+ +m[2]+ +m[3])/3;
 else if(m=r.q.match(/^Mua (\d+) bút, mỗi bút (\d+) nghìn\. Trả (\d+) nghìn/))expected=+m[3]-+m[1]*+m[2];
 else throw Error('Unhandled math question: '+r.q);
 assert.equal(Number(r.c),expected,r.q);
 assert.notEqual(Number(r.w),expected,'Distractor is correct: '+r.q);
 assert(Number.isInteger(expected)&&expected>=0,r.q);
}
