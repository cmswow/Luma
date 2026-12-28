"use strict";
// All paths are in the 2720 × 1530 painting's native coordinates.
const coastWhale=new Path2D(
  "M924 249 Q919 229 942 214 C1000 166 1184 188 1290 198 "+
  "C1473 220 1550 255 1656 249 Q1712 248 1816 218 Q1890 192 1931 212 "+
  "C1928 217 1852 227 1888 254 C2000 290 2187 286 2280 251 "+
  "Q2328 214 2276 184 C2220 154 2171 123 2197 61 "+
  "C2219 119 2398 69 2404 146 C2471 103 2517 135 2612 108 "+
  "L2604 121 2630 115 2618 155 Q2554 204 2480 206 "+
  "C2333 211 2383 279 2238 377 Q2203 328 2169 351 L2147 358 "+
  "Q2115 333 2099 376 Q2070 358 2064 405 L2049 394 Q2025 347 1980 363 "+
  "Q1948 385 1901 422 L1890 468 C1814 487 1720 504 1640 512 "+
  "L1663 537 1684 549 1738 599 Q1741 611 1669 594 Q1580 572 1547 544 L1502 519 "+
  "C1433 515 1358 496 1274 474 Q1281 498 1303 529 L1300 556 Q1304 590 1335 625 "+
  "Q1299 623 1220 562 Q1188 510 1184 441 Q1105 403 1050 355 L935 283 Q919 268 924 249Z"
);
function coastCanvas(w,h) {
  const c=document.createElement("canvas");c.width=w;c.height=h;
  const g=c.getContext("2d");
  g.scale(w/2720,h/1530);g.lineJoin="round";g.lineCap="round";
  return [c,g];
}
function coastLayers(source,sky){
  // Feather out across the open sky, never along the outline of a moving fin.
  const [bg,g]=coastCanvas(2720,1530);
  g.fillStyle=g.strokeStyle="white";g.filter="blur(55px)";
  g.fill(new Path2D("M693 -170H2510L2700 179 2410 354 2154 480 1921 535 1815 668 1643 686 1558 628 1414 699 1340 749 1122 659 1058 532 675 353Z"));
  g.lineWidth=35;g.filter="blur(7px)";g.stroke(coastWhale);g.fill(coastWhale);
  // Fade to the original wherever the tail and belly are anchored.
  const topCloud="M1823 552Q1920 407 1934 401Q1959 399 1976 379 Q1985 341 2039 365 L2065 405Q2077 361 2102 378Q2129 326 2160 357Q2197 335 2209 350Q2244 361 2244 425 L2260 520Z";
  g.globalCompositeOperation="destination-out";g.filter="blur(24px)";
  g.fill(new Path2D("M2468 -74H2790V412H2480L2582 185 2580 111 2432 60Z"));
  g.filter="blur(12px)";
  g.fill(new Path2D("M1907 391L2058 320 2185 312 2227 365 2254 440 2122 561 1888 547Z"));
  g.filter="none";g.globalCompositeOperation="source-in";
  g.drawImage(sky,0,0,2720,1530);
  g.globalCompositeOperation="destination-over";
  g.drawImage(source,0,0,2720,1530);
  // G travels with the whale. R stays in world space and hides the moving
  // silhouette where the original clouds and upper-right leaves cross it.
  const [shape,m]=coastCanvas(1360,765);
  m.fillStyle="#000";m.fillRect(0,0,2720,1530);
  m.fillStyle=m.strokeStyle="#0f0";m.filter="blur(1.35px)";
  m.lineWidth=5;m.fill(coastWhale);m.stroke(coastWhale);
  m.globalCompositeOperation="lighter";m.fillStyle="#f00";m.filter="blur(3px)";
  m.fill(new Path2D(topCloud));
  m.filter="blur(2px)";
  m.fill(new Path2D("M2605 92L2603 118 2627 117 2616 148 2614 170 2687 273 2720 273V0H2605Z"));
  m.strokeStyle="#00009f";m.filter="blur(9px)";m.lineWidth=29;m.stroke(coastWhale);
  return [bg,shape];
}
function coastZones(map,person,w,h){
  const [c,g]=coastCanvas(w,h);
  function draw(path,blur,thickness=0) {
    g.clearRect(0,0,2720,1530);g.filter="blur("+blur+"px)";
    g.lineWidth=thickness||1;
    for(const part of path.split(/(?=M)/)){
      if(!part.trim())continue;
      if(thickness)g.stroke(new Path2D(part));else g.fill(new Path2D(part));
    }
    return g.getImageData(0,0,w,h).data;
  }
  const sea=draw("M194 989L1068 989 1022 1006 810 1020 645 1056Q925 1063 1081 1087L998 1107 794 1142 631 1155 508 1127 454 1141 425 1091 321 1107 300 1034 195 1011Z",1.8);
  const rigid=draw("M0 380H174V1060H0Z M679 1115H716V1220H679Z "+
    "M1509 733L2720 274V870L2580 713L1900 772L1800 871L1757 845L1682 790L1532 821Z "+
    "M1798 680H1895V1245H1798Z M2595 665H2695V1270H2595Z M2169 1015H2655V1254H2169Z "+
    "M517 1205H2720V1292L512 1259Z M0 1245L1654 1529H1338L0 1294Z "+
    "M0 1401L740 1530H416L0 1460Z M1279 999L1403 1000L1468 1190L1206 1197Z",2.7);
  const wires=draw("M96 653Q377 1094 618 1147 M88 683Q341 1055 590 1145",4,46);
  const hair=draw("M1267 989Q1300 977 1313 952L1329 949Q1310 975 1306 1017L1275 1025Z",1.6);
  for(let j=0;j<map.length;j+=4){
    const x=((j>>2)%w)*2720/w,y=Math.floor((j>>2)/w)*1530/h;
    const free=(1-rigid[j+3]/255)*(1-wires[j+3]/255);
    // Near the sun and horizon, keep the light source steady.
    const fade=Math.min(1,Math.max(0,(959-y)/102),Math.max(0,(y-90)/320));
    const sun=Math.min(1,Math.max(0,(Math.hypot(x-513,y-949)-65)/105));
    map[j]=Math.round(map[j]*free*fade*sun);
    map[j+1]=Math.round(sea[j+3]*free);
    map[j+2]=Math.round(map[j+2]*free*(y>1080?1:.47));
    // Only the ends of the windblown strands should move.
    person[j]=hair[j+3];
    if(x>845&&x<2530&&y<650)map[j+3]=Math.min(map[j+3],20);
  }
}
