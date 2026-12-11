"""Isolated CPU reference for gravity-loaded grasp retention in MuJoCo."""
import argparse
import json
from pathlib import Path

import mujoco
import numpy as np


def run(friction, squeeze):
    model = mujoco.MjModel.from_xml_string(f"""
      <mujoco model="grasp_reference">
        <option timestep="0.002" gravity="0 0 -9.81" iterations="50"/>
        <worldbody>
          <geom name="floor" type="plane" size="1 1 .1"/>
          <body name="object" pos="0 0 .22">
            <freejoint/>
            <geom type="box" size=".022 .022 .025" mass=".12" friction="{friction} .005 .0001"/>
          </body>
          <body pos="-.033 0 .22">
            <joint name="left" type="slide" axis="1 0 0" damping="1" limited="true" range="-.01 .012"/>
            <geom type="box" size=".01 .024 .04" mass=".06" friction="{friction} .005 .0001"/>
          </body>
          <body pos=".033 0 .22">
            <joint name="right" type="slide" axis="-1 0 0" damping="1" limited="true" range="-.01 .012"/>
            <geom type="box" size=".01 .024 .04" mass=".06" friction="{friction} .005 .0001"/>
          </body>
        </worldbody>
        <actuator><motor joint="left"/><motor joint="right"/></actuator>
      </mujoco>""")
    data = mujoco.MjData(model)
    force = np.zeros(6)
    peak = 0.0
    contact_steps = 0
    peak_penetration = 0.0
    data.ctrl[:] = squeeze
    for _ in range(500):
        mujoco.mj_step(model, data)
        if data.ncon:
            contact_steps += 1
        for i in range(data.ncon):
            contact = data.contact[i]
            if 0 in contact.geom:
                continue
            mujoco.mj_contactForce(model, data, i, force)
            peak = max(peak, float(force[0]))
            peak_penetration = max(peak_penetration, -float(contact.dist))
    final_height = float(data.qpos[2])
    return dict(friction=friction, squeeze_n=squeeze, final_height_m=final_height,
                retained=final_height > .19, contact_steps=contact_steps,
                peak_pad_normal_n=peak, peak_pad_penetration_m=peak_penetration)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    results = [run(friction, squeeze) for friction, squeeze in ((.9, 4), (.05, 4), (.9, .25))]
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps({"mujoco": mujoco.__version__, "runs": results}, indent=2),
                           encoding="utf-8")
    if [row["retained"] for row in results] != [True, False, False]:
        raise SystemExit("Retention and slip did not match the pilot predictions")
